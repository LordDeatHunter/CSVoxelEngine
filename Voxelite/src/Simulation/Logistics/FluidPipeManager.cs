using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// The fluid pipes (plans/TODO.md P-20), a pipe kind of their own that never joins an item pipe: their networks
/// (<see cref="PipeNetworks"/>) reach into fluid cells, fluid outlets (<see cref="BlockType.IsFluidOutlet"/>),
/// barrels, ore washers and boilers (<see cref="PipeShape.IsPort"/>). Every <see cref="PipeConfig.FluidTransferSeconds"/> a network moves one source block: a pulling end in a fluid
/// source scoops it, and a delivering end takes it, an outlet pouring it into the cell under it (air, or the same fluid
/// flowing) and a barrel with room for a whole source filling with it. A pulling end in a barrel carries what its recipes
/// made there (tannin) on into the barrels at the delivering ends by the ml. A side's role (<see cref="Ports"/>, a pipe's
/// default delivers) is set with the wrench like an item pipe's. The scoop and the pour are the bucket's own edit paths
/// (they run the fluid, leaf-decay, save and network hooks), so every client sees the cells change. Molten metal rides
/// the same pipes: a pulling end in a smeltery (a kiln that is its own vessel) holding molten metal starts a pour of the
/// metal its faucets would pour into every delivering end's cast mold or basin that casts it, at a faucet's pace
/// (<see cref="CastingManager.TryStartFaucetPour"/>, drawn with no stream); the metal never becomes a cell. A pulling
/// end in a coke oven moves its creosote by the ml into the tank of a boiler at a delivering end. Built without
/// <paramref name="kilns"/> and <paramref name="casting"/> (a test's), it pours no metal. Authoritative side only; main
/// thread only.
/// </summary>
public sealed class FluidPipeManager(KilnManager? kilns = null, CastingManager? casting = null, CokeOvenManager? ovens = null)
{
    private readonly PipeSweep _sweep = new(PipeKind.Fluid, PipeConfig.FluidTransferSeconds);

    /// <summary>Each fluid pipe's side roles: which arms scoop sources and which deliver.</summary>
    public SideRoles Ports { get; } = new(SideRoles.PipeDefault);

    /// <summary>
    /// One authoritative frame: every <see cref="PipeConfig.FluidTransferSeconds"/>, finds the fluid pipes of the loaded
    /// chunks, forgets the roles of pipes that are gone and moves one source along each network that has somewhere to put
    /// it, through <paramref name="scoop"/> (empties a source cell) and <paramref name="pour"/> (sets a source cell).
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, BarrelManager barrels, Func<Vector3, bool> scoop,
        Func<Vector3, ushort, bool> pour)
    {
        _sweep.Run(deltaTime, chunks, Ports, ends => Transfer(ends, chunks, barrels, scoop, pour));
    }

    // Molten metal first, then the first pulling end in a source whose fluid some delivering end takes gives that one
    // source
    private void Transfer(List<PipeEnd> ends, ChunkManager chunks, BarrelManager barrels, Func<Vector3, bool> scoop,
        Func<Vector3, ushort, bool> pour)
    {
        var takers = ends.Where(e => Ports.Pushes(e.Pipe, e.Face)).ToList();
        if (takers.Count == 0) return;
        PourMolten(ends, takers, chunks);
        MoveLiquid(ends, takers, chunks);
        MoveBetweenBarrels(ends, takers, barrels);
        foreach (var giver in ends.Where(e => Ports.Pulls(e.Pipe, e.Face)))
        {
            var (gx, gy, gz) = giver.Target;
            if (!chunks.TryGetCell(gx, gy, gz, out var fluid, out var state) || !BlockType.IsFluid(fluid)
                || BlockType.IsStillFluid(fluid) || !FluidState.IsSource(state))
                continue;
            for (var i = 0; i < takers.Count; i++)
            {
                var taker = takers[(i + _sweep.Turn) % takers.Count];
                if (taker.Target == giver.Target || !Takes(taker.Target, fluid, chunks, barrels)) continue;
                if (!scoop(new Vector3(gx, gy, gz))) return;
                Give(taker.Target, fluid, chunks, barrels, pour);
                return;
            }
        }
    }

    // Every pulling end in a smeltery with molten metal pours the metal its faucets would into each idle mold at a
    // delivering end that casts it
    private void PourMolten(List<PipeEnd> ends, List<PipeEnd> takers, ChunkManager chunks)
    {
        if (kilns == null || casting == null) return;
        foreach (var giver in ends.Where(e => Ports.Pulls(e.Pipe, e.Face)))
        {
            var (gx, gy, gz) = giver.Target;
            if (!Multiblock.TryResolveAnchor(chunks, gx, gy, gz, out var anchor, out _, out var type)
                || type?.Kiln is not { IsVessel: true }
                || kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is not { } state)
                continue;
            var material = KilnManager.PourMaterial(state);
            if (material == 0) continue;
            foreach (var taker in takers)
            {
                var (mx, my, mz) = taker.Target;
                var mold = chunks.GetBlockGlobal(mx, my, mz);
                if (!ContentRegistry.IsCastMold(mold) || casting.StateAt(mx, my, mz) is { Pouring: true }) continue;
                casting.TryStartFaucetPour(new Vector3(mx, my, mz), mold, anchor, material, stream: false);
            }
        }
    }

    // Every pulling end in a coke oven gives one delivering end's hearth the liquid it burns
    private void MoveLiquid(List<PipeEnd> ends, List<PipeEnd> takers, ChunkManager chunks)
    {
        if (kilns == null || ovens is not { HasAny: true }) return;
        foreach (var giver in ends.Where(e => Ports.Pulls(e.Pipe, e.Face)))
        {
            var (gx, gy, gz) = giver.Target;
            if (!Multiblock.TryResolveAnchor(chunks, gx, gy, gz, out var from, out _, out _)
                || ovens.StateAt(from) is not { LiquidMl: > 0 } oven)
                continue;
            for (var i = 0; i < takers.Count; i++)
            {
                var (tx, ty, tz) = takers[(i + _sweep.Turn) % takers.Count].Target;
                if (!Multiblock.TryResolveAnchor(chunks, tx, ty, tz, out var to, out var facing, out var type)
                    || type?.Kiln is not { LiquidCapMl: > 0 })
                    continue;
                kilns.Ensure(to, facing, type.Id);
                var moved = kilns.AddLiquid(to, oven.Profile.LiquidId, Math.Min(oven.LiquidMl, PipeConfig.LiquidMlPerTransfer));
                if (moved == 0) continue;
                ovens.Drain(from, moved);
                break;
            }
        }
    }

    // Every pulling end in a barrel gives one other barrel at a delivering end what a recipe made in it; its water stays
    private void MoveBetweenBarrels(List<PipeEnd> ends, List<PipeEnd> takers, BarrelManager barrels)
    {
        if (!barrels.HasAny) return;
        foreach (var giver in ends.Where(e => Ports.Pulls(e.Pipe, e.Face)))
        {
            if (barrels.StateAt(giver.Target.X, giver.Target.Y, giver.Target.Z) is not { } from) continue;
            foreach (var (liquid, _) in from.Contents.Liquids)
            {
                var free = liquid.MaterialId == 0 ? 0 : BarrelRules.DrainableMl(from.Contents, liquid);
                if (free > 0 && TryFillBarrel(giver.Target, from, takers, barrels, liquid, free)) break;
            }
        }
    }

    private bool TryFillBarrel((int X, int Y, int Z) source, BarrelManager.BarrelState from, List<PipeEnd> takers,
        BarrelManager barrels, BarrelLiquid liquid, int free)
    {
        for (var i = 0; i < takers.Count; i++)
        {
            var target = takers[(i + _sweep.Turn) % takers.Count].Target;
            if (target == source || barrels.StateAt(target.X, target.Y, target.Z) is not { Profile: { } profile } to
                || BarrelRules.WhyNotPour(to.Contents, profile, liquid, 1) != null)
                continue;
            var ml = Math.Min(Math.Min(free, PipeConfig.LiquidMlPerTransfer), BarrelRules.RoomMl(to.Contents, profile));
            to.Contents = to.Contents.WithLiquid(liquid, ml);
            from.Contents = from.Contents.WithLiquid(liquid, -ml);
            return true;
        }
        return false;
    }

    /// <summary>Whether a fluid pipe against <paramref name="cell"/>, with its arm into it, belongs to a network with a
    /// pulling end in a water source (<see cref="BlockType.IsWater"/>: never lava or oil): what waters an ore washer or a boiler without using the water up.</summary>
    public bool SuppliesWater(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            var (dx, dy, dz) = SideRoles.Faces[face];
            var pipe = (cell.X + dx, cell.Y + dy, cell.Z + dz);
            if (PipeShape.KindOf(chunks.GetBlockGlobal(pipe.Item1, pipe.Item2, pipe.Item3)) != PipeKind.Fluid
                || (PipeShape.ConnectionMaskAt(chunks, pipe.Item1, pipe.Item2, pipe.Item3) & 1 << SideRoles.Opposite(face)) == 0)
                continue;
            foreach (var end in PipeNetworks.EndsOf(pipe, chunks, new HashSet<(int X, int Y, int Z)>()))
            {
                if (!Ports.Pulls(end.Pipe, end.Face)) continue;
                var (wx, wy, wz) = end.Target;
                if (chunks.TryGetCell(wx, wy, wz, out var fluid, out var state) && BlockType.IsWater(fluid)
                    && FluidState.IsSource(state))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Whether the delivering end at <paramref name="cell"/> takes a source of <paramref name="fluid"/>: an
    /// outlet over air or that fluid flowing, or a barrel that takes a whole source of it.</summary>
    public static bool Takes((int X, int Y, int Z) cell, ushort fluid, ChunkManager chunks, BarrelManager barrels)
    {
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) return false;
        if (BlockType.IsFluidOutlet(id))
            return chunks.TryGetCell(cell.X, cell.Y - 1, cell.Z, out var below, out var belowState)
                   && (below == 0 || (below == fluid && !FluidState.IsSource(belowState)));
        return BlockType.ById[id]?.Barrel is { } barrel
               && BarrelRules.WhyNotPour(barrels.StateAt(cell.X, cell.Y, cell.Z)?.Contents ?? default, barrel,
                   BarrelLiquid.Fluid(fluid), BarrelConfig.SourceMl) == null;
    }

    private static void Give((int X, int Y, int Z) cell, ushort fluid, ChunkManager chunks, BarrelManager barrels,
        Func<Vector3, ushort, bool> pour)
    {
        var id = chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z);
        if (BlockType.IsFluidOutlet(id))
        {
            pour(new Vector3(cell.X, cell.Y - 1, cell.Z), fluid);
            return;
        }
        var barrel = barrels.Ensure(new Vector3(cell.X, cell.Y, cell.Z), id);
        barrel.Contents = barrel.Contents.WithLiquid(BarrelLiquid.Fluid(fluid), BarrelConfig.SourceMl);
    }
}
