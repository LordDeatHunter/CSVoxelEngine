using System;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Pyramids;

namespace VoxelEngine.Simulation;

/// <summary>The world's one site lock (<see cref="Chunks.ChunkManager.SiteLock"/>), asked of every kind of structure that is
/// locked until it is conquered: the desert pyramids and the Lost Gardens.</summary>
internal static class SiteLocks
{
    /// <summary>The lock of a world with these managers. The authoritative side knows where every structure stands, so a
    /// cell is locked when one of them locks it. A client (<paramref name="mirrored"/>) knows for sure only where the
    /// conquered ones are: a site-locked block stands only in such a structure, so it is locked unless one of them says its
    /// cell is conquered.</summary>
    internal static Func<int, int, int, bool> Of(PyramidManager pyramids, GardenManager gardens, bool mirrored) => mirrored
        ? (x, y, z) => pyramids.IsLocked(x, y, z) && gardens.IsLocked(x, y, z)
        : (x, y, z) => pyramids.IsLocked(x, y, z) || gardens.IsLocked(x, y, z);
}
