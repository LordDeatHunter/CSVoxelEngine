using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.RandomTicks;

namespace VoxelEngine.Simulation.SkyFauna;

/// <summary>
/// Puts the cache a <see cref="ShrineFox"/> digs up into the world: a chest sunk in the turf where the ground was, through
/// the full edit path (<see cref="RandomTickCells.Replace"/>: saved, journaled to clients, remeshed, with every
/// neighbor's hook), filled at once from the cache's own loot table (<see cref="ChestManager.Fill"/>). From then on it is
/// an ordinary chest somebody placed. Authoritative side, main thread only.
/// </summary>
internal sealed class FoxCaches(RandomTickCells cells, ChestManager chests)
{
    /// <summary>The chest the cache is kept in.</summary>
    public const string ChestBlock = "ruin_chest_sky";

    /// <summary>The loot table (<c>assets/data/loot</c>) it is filled from.</summary>
    public const string LootTable = "fox_cache";

    /// <summary>Lays down whatever the foxes among <paramref name="animals"/> dug up this frame.
    /// <paramref name="playSound"/> is told the sound of the earth coming up.</summary>
    public void Update(IReadOnlyList<Animal> animals, ChunkManager chunks, Action<string, Vector3>? playSound)
    {
        for (var i = 0; i < animals.Count; i++)
        {
            if (animals[i] is not ShrineFox fox || !fox.TryTakeUnearthed(out var cell)) continue;
            // Its lid opens toward the fox, which sits on the side its follower came from
            if (Lay(chunks, cell, fox.Position)) playSound?.Invoke("hit_grass", FoxTrail.FloorOf(cell) + Vector3.UnitY);
        }
    }

    private bool Lay(ChunkManager chunks, (int X, int Y, int Z) cell, Vector3 toward)
    {
        var chest = ContentRegistry.RequireBlock(ChestBlock);
        // The cell may have changed under the fox's paws: only natural ground is dug up
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var ground, out _) || !BlockType.IsSolid(ground)
            || chunks.IsPlayerPlaced(cell.X, cell.Y, cell.Z)) return false;

        if (!Placement.TryMount(chest.Id, 0, Vector3.UnitY, fillsHitCell: false, FoxTrail.FloorOf(cell) - toward,
                out var id, out var state)) return false;
        cells.BeginFrame(chunks);
        var laid = cells.Replace(cell.X, cell.Y, cell.Z, id, state);
        cells.FlushDirty();
        if (!laid) return false;
        // Nobody's ruin: marked as laid by hand it is never sealed again as one of worldgen's (LootChestSeal)
        chunks.MarkPlayerPlaced(cell.X, cell.Y, cell.Z);
        chests.Fill(chunks, cell.X, cell.Y, cell.Z, LootTable);
        return true;
    }
}
