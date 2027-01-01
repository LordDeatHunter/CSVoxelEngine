using System;
using VoxelEngine.Lod;

namespace VoxelEngine.Settings;

/// <summary>
/// The Far Distance option's levels (<see cref="GraphicsOptions.FarDistance"/>): how far the terrain past the real chunks
/// draws. The first ends with the rings built from the world's own blocks; every other adds the outermost ring, a chunk
/// a block (<see cref="LodRegion.DistantLevel"/>), out to its distance. Each player's own: a client of a server asks for
/// as much as its own option says. GL-free.
/// </summary>
public static class FarDistances
{
    /// <summary>The level without the outermost ring.</summary>
    public const int Shortest = 0;

    private static readonly int[] BlocksOf = [2048, 4096, 6144, 8192];

    /// <summary>The farthest level.</summary>
    public static int Farthest => BlocksOf.Length - 1;

    /// <summary>The settings row's labels, indexed by level.</summary>
    public static readonly string[] Names = Array.ConvertAll(BlocksOf, blocks => $"{blocks} blocks");

    /// <summary>The distance of <paramref name="level"/> in blocks; an out-of-range level clamps.</summary>
    public static int Blocks(int level) => BlocksOf[Math.Clamp(level, Shortest, Farthest)];

    /// <summary>The outermost ring's radius in its regions at <paramref name="level"/>; 0 is no ring.</summary>
    public static int DistantRadius(int level) =>
        level <= Shortest ? 0 : Blocks(level) / LodRegion.Levels[LodRegion.DistantLevel].RegionBlocks;

    /// <summary>How much farther the clear air's fog reaches than at the shortest level, so it still ends just short of
    /// the last terrain.</summary>
    public static float FogScale(int level) => Blocks(level) / (float)BlocksOf[Shortest];
}
