using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Interaction.Stations;

/// <summary>
/// The crouched right-click that takes every input back out of a station: the material of a quern, a spinning wheel or a
/// loom, the stacks in a machine, the stack and second input on a work station, everything in a barrel but its liquid (the finished leather too: a plain click only puts things in there), what still dries
/// on a rack (with the salt of what has not started) or cooks on a campfire, the log on a stump, what waits in an alembic, and the charge and unburnt fuel of a
/// kiln, a smeltery, a bloomery or a coke oven. The work done on them is lost; what is finished stays for a plain click. It
/// goes into the inventory, and what does not fit drops at the player's feet. Whatever is in hand, except a thing whose own
/// crouched click works the station (<see cref="HasClickOfItsOwn"/>) and a block, which was placed before this is asked. A
/// station with nothing to take leaves the click to the rest of the chain. Singleplayer, a client's prediction on its mirror
/// and the server's replay of its <see cref="Networking.NetIntentKind.Use"/> all run this. Owned by
/// <see cref="BlockInteractions"/>; main thread only.
/// </summary>
internal sealed class StationTakeOut(World world, ChunkManager chunks)
{
    // Dropped at the middle of the lower body, which is free space wherever a player stands
    private static readonly Vector3 FeetBelowEye = new(0f, Camera.EyeHeight - 0.5f, 0f);

    /// <summary>Whether a crouched click since this was last cleared aimed at a station that holds inputs, taken out or
    /// not: the hold that made it does nothing more there.</summary>
    internal bool AtStation { get; set; }

    /// <summary>Runs the click of <paramref name="player"/>; true when it took something out.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (!player.IsSneaking || !player.Raycast(maxDistance, chunks, out var hit, out _)
            || !TryStationAt(hit.BlockCell(), out var cell, out var type))
            return false;
        AtStation = true;
        if (HasClickOfItsOwn(player.Inventory.HeldItem, type, cell)) return false;

        var inputs = new List<ushort>();
        TakeInputs(type, cell, inputs);
        if (inputs.Count == 0) return false;
        foreach (var (id, count) in DropManager.Piles(inputs))
        {
            var left = count - player.Inventory.AddUpTo(id, count);
            if (!world.IsClientMode) world.DropSpawner.SpawnAt(id, player.Eye - FeetBelowEye, count: left);
        }
        // It sounds coming out as it did going in, for everyone near but the player whose own client already played it
        if (ItemRegistry.TryGet(inputs[0]) is { } first)
            world.Sounds.PlayAt(first.InsertSfx, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f), player.PlayerId);
        return true;
    }

    // The station the cell belongs to and the cell its state is kept under: a structure's anchor, an alembic's cauldron
    private bool TryStationAt((int X, int Y, int Z) at, out (int X, int Y, int Z) cell, out BlockType type)
    {
        cell = at;
        type = null!;
        if (Multiblock.TryResolveAnchor(chunks, at.X, at.Y, at.Z, out var anchor, out _, out _)) cell = anchor.BlockCell();
        else if (AlembicManager.LowerCellOf(chunks, at) is { } lower) cell = lower;
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) || BlockType.ById[id] is not { } found) return false;
        type = found;
        return type.Kiln != null || type.Bloomery != null || type.CokeOven != null || type.HandStation != null
               || type.WorkStation != null || type.Barrel != null || type.Drying != null || type.IsStump
               || type.Renderer == BlockRenderer.BranchPile || type.ArcanaWork?.Kind == ArcanaWorkKind.Alembic
               || MachineKinds.HoldsInput(MachineOf(type));
    }

    private static MachineKind MachineOf(BlockType type) => type.Power?.Machine ?? MachineKind.None;

    // Whether the held thing works the station by its own click, crouched too: what lights a fire, a vessel that pours,
    // draws or stands there, a part to fit, what a crouched click loads by the armful (a coke oven) or as a bake input (a
    // kiln), and a station's tool with a recipe to pick
    private bool HasClickOfItsOwn(Item? held, BlockType type, (int X, int Y, int Z) cell)
    {
        if (held == null) return false;
        var lights = held.UseAction == ItemUseAction.IgniteCampfire;
        var vessel = held.StandsAsId != 0 || held.LiquidId != 0 || LiquidVessels.HoldsByMl(held);
        if (type.Kiln is { } kiln)
            return lights || vessel || held.Id == kiln.Carburize?.Fitting?.ItemId
                   || (held.FuelSeconds > 0f && KilnBakeChamber.RecipeFor(held.Id) != null);
        if (type.CokeOven != null)
            return lights || vessel || held.FuelSeconds > 0f || ContentRegistry.DryBurnRecipeForInput(held.Id) != null;
        if (type.Bloomery != null) return lights;
        if (type.Renderer == BlockRenderer.BranchPile) return lights && !world.Stations.Campfires.IsLit(cell.X, cell.Y, cell.Z);
        if (type.WorkStation is { } station)
            return Mining.IsStationTool(held, station)
                   && world.Stations.Smithing.WorkStations.StateAt(cell.X, cell.Y, cell.Z)?.OfferedHere.Count > 1;
        // A barrel gives its things to an empty hand only: a hide, bark or powder in hand goes in
        return type.Barrel != null || (vessel && (type.Drying != null || type.IsStump));
    }

    private void TakeInputs(BlockType type, (int X, int Y, int Z) cell, List<ushort> output)
    {
        var (x, y, z) = cell;
        var at = new Vector3(x, y, z);
        if (type.Kiln != null) TakeFromKiln(world.Stations.Kilns.StateAt(x, y, z), output);
        else if (type.Bloomery != null) world.Stations.Smithing.Bloomeries.TakeInputs(at, output);
        else if (type.CokeOven != null) world.Stations.Smithing.CokeOvens.TakeInputs(at, output);
        else if (type.HandStation != null) world.Stations.Querns.TakeInputs(x, y, z, output);
        else if (type.WorkStation != null) world.Stations.Smithing.WorkStations.TakeInputs(at, output);
        else if (type.Barrel != null) world.Stations.Smithing.Barrels.TakeItems(at, output);
        else if (type.Drying != null) world.Stations.Smithing.Racks.TakeInputs(at, output);
        else if (type.Renderer == BlockRenderer.BranchPile) world.Stations.Campfires.TakeInputs(x, y, z, output);
        else if (type.IsStump)
        {
            if (world.Stations.Stumps.TryTake(x, y, z) is not 0 and var log) output.Add(log);
        }
        else if (type.ArcanaWork != null)
        {
            if (world.Stations.Works.Alembics.TryTake(cell, out var id, out var count)) Add(output, id, count);
        }
        else if (world.Stations.Machines.TryTake(cell, out var held))
            foreach (var (id, count) in held)
                Add(output, id, count);
    }

    // The unburnt fuel, what waits to bake, heat or carburize, and the charge no fire has melted: the vessel stays, with its
    // molten metal and the part of a piece that is melting
    private static void TakeFromKiln(KilnManager.KilnState? state, List<ushort> output)
    {
        if (state == null) return;
        if (StationFuel.IsSolid(state.FuelItemId))
        {
            Add(output, state.FuelItemId, state.Fuel);
            state.Fuel = 0;
        }
        state.Bake.TakeInputs(output);
        if (state.Profile.Carburize is { } carburize) state.Carburizer.TakeInputs(output, carburize);
        var before = output.Count;
        state.Contents = CrucibleCharge.TakeUnmelted(state.Contents, output, keepSlivers: true);
        if (output.Count > before) state.MeltLeft = state.Profile.MeltSeconds;
    }

    private static void Add(List<ushort> output, ushort id, int count)
    {
        for (var i = 0; i < count; i++) output.Add(id);
    }
}
