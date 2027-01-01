using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction.Wheels;

/// <summary>
/// GL-free: which of a big wheel's cells (<see cref="WheelShape"/>) stand in the loaded world, and the rule of what a
/// wheel may stand in. A wheel is its hub and the rim cells round it that name that hub, so two wheels side by side never
/// take each other's cells. Shared by the edits (<see cref="WheelEdits"/>), a blast, the power networks and the label.
/// </summary>
public static class WheelCells
{
    /// <summary>The hub's cell of the wheel the cell belongs to, or the cell itself when it is no wheel's.</summary>
    public static (int X, int Y, int Z) HubAt(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state) && WheelShape.TryHubOf(id, state, cell, out var hub)
            ? hub
            : cell;

    /// <summary>Whether <paramref name="cell"/> holds the rim block <paramref name="own"/> of the wheel whose hub block is
    /// <paramref name="hub"/>, dry or flooded (<paramref name="id"/>).</summary>
    public static bool IsRim(ChunkManager chunks, BlockType hub, (int X, int Y, int Z) cell, byte own, out ushort id) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out id, out var state)
        && FloodedBlocks.DryOf(id) == hub.WheelRimId && FloodedBlocks.OwnState(id, state) == own;

    /// <summary>
    /// Every cell that stands of the wheel the block <paramref name="id"/> (state <paramref name="state"/>) in
    /// <paramref name="cell"/> is or was part of, that cell left out: its hub, when <paramref name="hubStands"/>, and its
    /// rim. Empty for a block of no wheel.
    /// </summary>
    public static List<Vector3> OthersOf(ChunkManager chunks, ushort id, byte state, Vector3 cell, out bool hubStands)
    {
        var others = new List<Vector3>();
        hubStands = false;
        var at = cell.BlockCell();
        if (!WheelShape.TryHubOf(id, state, at, out var hub)) return others;

        var axis = WheelShape.AxisOf(id, state);
        var hubId = WheelShape.HubBlockOf(id);
        hubStands = hub == at || (chunks.TryGetCell(hub.X, hub.Y, hub.Z, out var there, out var thereState)
                                  && FloodedBlocks.DryOf(there) == hubId && WheelShape.AxisOf(there, thereState) == axis);
        if (hubStands && hub != at) others.Add(new Vector3(hub.X, hub.Y, hub.Z));
        foreach (var (rim, own) in WheelShape.RimOf(hub, axis))
            if (rim != at && IsRim(chunks, BlockType.ById[hubId]!, rim, own, out _))
                others.Add(new Vector3(rim.X, rim.Y, rim.Z));
        return others;
    }

    /// <summary>
    /// Clears what still stands of the wheel whose cell <paramref name="cell"/>, holding <paramref name="id"/>, a batch
    /// (a blast) just cleared, so it never leaves part of a wheel behind. Raw clears (saved and journaled to every client):
    /// the caller remeshes and runs the edit hooks round each of <paramref name="cleared"/>. <paramref name="drops"/> is the
    /// block the wheel drops, once: its hub's, or 0 when its hub was gone already.
    /// </summary>
    public static bool TryClearRest(ChunkManager chunks, ushort id, byte state, Vector3 cell, out List<Vector3> cleared,
        out ushort drops)
    {
        cleared = [];
        drops = 0;
        if (!WheelShape.IsWheelCell(id)) return false;
        cleared = OthersOf(chunks, id, state, cell, out var hubStands);
        if (hubStands) drops = WheelShape.HubBlockOf(id);
        foreach (var other in cleared)
        {
            var (x, y, z) = other.BlockCell();
            chunks.ChunkAt(x, y, z)?.ClearBlockAt(other);
            chunks.UnmarkPlayerPlaced(x, y, z);
        }
        return true;
    }

    /// <summary>
    /// Whether the wheel's block <paramref name="wheelId"/> may stand in a cell holding <paramref name="existing"/>: air, the
    /// fluid that flows through it at any level, or what any block placed there takes over (<see cref="Placement.TakesOver"/>:
    /// grass, a flower, thin snow). Never another fluid, which it would swallow.
    /// </summary>
    public static bool MayStandIn(ushort wheelId, ushort existing, byte existingState) =>
        existing == BlockType.Air || existing == BlockType.FloodFluidById[wheelId]
                                  || Placement.TakesOver(existing, existingState, wheelId);

    /// <summary>
    /// The block and state that puts <paramref name="wheelId"/> (its own state <paramref name="own"/>) into a cell holding
    /// <paramref name="existing"/>: flooded at the level the cell's fluid stands at (a source where a plant stood in it), so
    /// placing a wheel swallows no water, else dry.
    /// </summary>
    public static (ushort Id, byte State) Standing(ushort wheelId, byte own, ushort existing, byte existingState)
    {
        var fluid = BlockType.FloodFluidById[wheelId];
        var level = existing == fluid ? existingState : (byte)0;
        if (existing == fluid || BlockType.SubmergedInById[existing] == fluid)
            FloodedBlocks.TryFill(ref wheelId, ref own, fluid, level);
        return (wheelId, own);
    }
}
