using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.Simulation;

namespace VoxelEngine.Farming;

/// <summary>
/// Picking a ripe plant without breaking it (a block's <c>harvest</c>, <see cref="Content.Blocks.HarvestProfile"/>): a
/// right-click on a ripe crop or cotton plant (<see cref="TryHarvest"/>, in the right-click chain) or a scythe's sweep
/// passing over one (<see cref="TryHarvestCell"/>, from <see cref="Interaction.Players.PlayerActions.ReapFor"/>) rolls the harvest's loot as drops at
/// the cell and sets the cell back to its reset stage, so the block stays where it stood. An unripe cell is left alone.
/// The stage goes through <see cref="Interaction.BlockInteractions.WriteCellState"/>, the state write's edit path
/// (remesh, fluid and decay schedules, the client's prediction staging); the loot is rolled only where the world is
/// simulated, so a client predicts the stage and the server's drops reach it. Owned by
/// <see cref="Interaction.BlockInteractions"/>; main thread only.
/// </summary>
internal sealed class CropHarvest(ChunkManager chunks, DropManager drops, Action<Vector3, byte> writeState, bool clientMode,
    Action<Vector3, int> picked)
{
    /// <summary>Harvests the ripe cell <paramref name="player"/> aims at; false (nothing done) when the aim rests on
    /// anything else, so the click falls through to the held item.</summary>
    internal bool TryHarvest(float maxDistance, PlayerContext player) =>
        player.Raycast(maxDistance, chunks, out var hit, out _) && TryHarvestCell(hit, player.PlayerId);

    /// <summary>Harvests cell <paramref name="cell"/> when it holds a ripe harvestable plant; false otherwise.
    /// <paramref name="predictedBy"/> is the server id of the player whose own client already showed and sounded the
    /// pick (its right-click), 0 for a harvest nobody predicted (a scythe's sweep).</summary>
    internal bool TryHarvestCell(Vector3 cell, int predictedBy = 0)
    {
        var (x, y, z) = cell.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)
            || BlockType.ById[id]?.Harvest is not { } harvest || !harvest.IsRipe(state))
            return false;
        var at = new Vector3(x, y, z);
        if (!clientMode) drops.SpawnTable(harvest.Loot, at, state);
        writeState(at, harvest.Reset);
        picked(at, predictedBy);
        return true;
    }
}
