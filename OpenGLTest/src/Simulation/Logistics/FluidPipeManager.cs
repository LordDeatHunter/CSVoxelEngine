using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Leatherwork;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// The fluid pipes (plans/TODO.md P-20), a pipe kind of their own that never joins an item pipe: their networks
/// (<see cref="PipeNetworks"/>) reach into fluid cells, fluid outlets (<see cref="BlockType.IsFluidOutlet"/>) and tanning
/// vats. Every <see cref="PipeConfig.FluidTransferSeconds"/> a network moves one source block: a pulling end in a fluid
/// source scoops it, and a delivering end takes it, an outlet pouring it into the cell under it (air, or the same fluid
/// flowing) and a dry vat whose water item pours that fluid filling with it. A side's role (<see cref="Ports"/>, a pipe's
/// default delivers) is set with the wrench like an item pipe's. The scoop and the pour are the bucket's own edit paths
/// (they run the fluid, leaf-decay, save and network hooks), so every client sees the cells change. Authoritative side
/// only; main thread only.
/// </summary>
public sealed class FluidPipeManager
{
    private float _clock;
    private int _turn;

    /// <summary>Each fluid pipe's side roles: which arms scoop sources and which deliver.</summary>
    public SideRoles Ports { get; } = new(SideRoles.PipeDefault);

    /// <summary>
    /// One authoritative frame: every <see cref="PipeConfig.FluidTransferSeconds"/>, finds the fluid pipes of the loaded
    /// chunks, forgets the roles of pipes that are gone and moves one source along each network that has somewhere to put
    /// it, through <paramref name="scoop"/> (empties a source cell) and <paramref name="pour"/> (sets a source cell).
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, TanningVatManager vats, Func<Vector3, bool> scoop,
        Func<Vector3, ushort, bool> pour)
    {
        if (deltaTime <= 0f) return;
        _clock -= deltaTime;
        if (_clock > 0f) return;
        _clock = PipeConfig.FluidTransferSeconds;
        var pipes = PipeNetworks.Pipes(chunks, PipeKind.Fluid);
        foreach (var cell in Ports.Cells.Where(c => chunks.ChunkAt(c.X, c.Y, c.Z) != null && !pipes.Contains(c)).ToList())
            Ports.Forget(cell);
        _turn++;
        var seen = new HashSet<(int X, int Y, int Z)>();
        foreach (var pipe in pipes)
        {
            if (seen.Contains(pipe)) continue;
            Transfer(PipeNetworks.EndsOf(pipe, chunks, seen), chunks, vats, scoop, pour);
        }
    }

    // The first pulling end in a source whose fluid some delivering end takes gives that one source
    private void Transfer(List<PipeEnd> ends, ChunkManager chunks, TanningVatManager vats, Func<Vector3, bool> scoop,
        Func<Vector3, ushort, bool> pour)
    {
        var takers = ends.Where(e => Ports.Pushes(e.Pipe, e.Face)).ToList();
        if (takers.Count == 0) return;
        foreach (var giver in ends.Where(e => Ports.Pulls(e.Pipe, e.Face)))
        {
            var (gx, gy, gz) = giver.Target;
            if (!chunks.TryGetCell(gx, gy, gz, out var fluid, out var state) || !BlockType.IsFluid(fluid)
                || !FluidState.IsSource(state))
                continue;
            for (var i = 0; i < takers.Count; i++)
            {
                var taker = takers[(i + _turn) % takers.Count];
                if (taker.Target == giver.Target || !Takes(taker.Target, fluid, chunks, vats)) continue;
                if (!scoop(new Vector3(gx, gy, gz))) return;
                Give(taker.Target, fluid, chunks, vats, pour);
                return;
            }
        }
    }

    /// <summary>Whether the delivering end at <paramref name="cell"/> takes a source of <paramref name="fluid"/>: an
    /// outlet over air or that fluid flowing, or a dry vat whose water item pours it.</summary>
    public static bool Takes((int X, int Y, int Z) cell, ushort fluid, ChunkManager chunks, TanningVatManager vats)
    {
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) return false;
        if (BlockType.IsFluidOutlet(id))
            return chunks.TryGetCell(cell.X, cell.Y - 1, cell.Z, out var below, out var belowState)
                   && (below == 0 || (below == fluid && !FluidState.IsSource(belowState)));
        return BlockType.ById[id]?.Tanning is { } vat && ItemRegistry.TryGet(vat.WaterId)?.UseFluidId == fluid
               && vats.StateAt(cell.X, cell.Y, cell.Z) is not { Water: true };
    }

    private static void Give((int X, int Y, int Z) cell, ushort fluid, ChunkManager chunks, TanningVatManager vats,
        Func<Vector3, ushort, bool> pour)
    {
        var id = chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z);
        if (BlockType.IsFluidOutlet(id))
        {
            pour(new Vector3(cell.X, cell.Y - 1, cell.Z), fluid);
            return;
        }
        var at = new Vector3(cell.X, cell.Y, cell.Z);
        vats.Ensure(at, id);
        vats.TryUse(at, BlockType.ById[id]!.Tanning!.WaterId, 0, out _);
    }
}
