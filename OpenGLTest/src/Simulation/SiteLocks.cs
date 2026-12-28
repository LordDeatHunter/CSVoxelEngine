using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Shrines;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation;

/// <summary>The world's one site lock (<see cref="Chunks.ChunkManager.SiteLock"/>), asked of every kind of structure that is
/// locked until it is conquered or opened (the desert pyramids, the Lost Gardens and the jungle shrines), and its one chest lock
/// (<see cref="Chunks.ChunkManager.ChestLock"/>), asked of every kind that holds chests behind something shut.</summary>
internal static class SiteLocks
{
    /// <summary>The lock of a world with these managers. The authoritative side knows where every structure stands, so a
    /// cell is locked when one of them locks it. A client (<paramref name="mirrored"/>) knows for sure only where the
    /// conquered ones are: a site-locked block stands only in such a structure, so it is locked unless one of them says its
    /// cell is conquered.</summary>
    internal static Func<int, int, int, bool> Of(PyramidManager pyramids, GardenManager gardens, JungleShrineManager shrines,
        bool mirrored) => mirrored
        ? (x, y, z) => pyramids.IsLocked(x, y, z) && gardens.IsLocked(x, y, z) && shrines.IsLocked(x, y, z)
        : (x, y, z) => pyramids.IsLocked(x, y, z) || gardens.IsLocked(x, y, z) || shrines.IsLocked(x, y, z);

    /// <summary>The chest lock of a world with these managers: a battle tower's chest is barred while its floor is not open
    /// yet, a Lost Garden's while a gate on the way to it is shut and a pyramid's treasury chest while the pharaoh lives. A
    /// chest block stands only in its own kind of structure, so a client answers with the same rules from what it was told.
    /// The volcano needs none: its chests are unbreakable and take a key;
    /// nor does a jungle shrine: nothing gets to its treasure past the doors.</summary>
    internal static Func<ushort, byte, int, int, int, bool> ChestsOf(TowerManager towers, PyramidManager pyramids,
        GardenManager gardens) => (id, state, x, y, z) =>
    {
        if (id == TowerPalette.ChestBlock) return towers.IsChestBarred((x, y, z));
        if (id == GardenPalette.Chest || id == GardenPalette.TreasuryChest) return gardens.IsChestBarred(x, y, z);
        return id == PyramidPalette.Chest && ChestProfile.TierOf(state) == PyramidPalette.TreasuryTier
            && pyramids.IsLocked(x, y, z);
    };
}
