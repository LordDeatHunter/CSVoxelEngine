using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// The pits in the underground jungle's floor: black tar in the open, deep mud in the wet and overgrown ground. At most one
/// <see cref="MirePit"/> per chunk column, read off that column's finished <see cref="LandChunk"/> alone and wholly inside it.
/// It lies on level, whole ground, never on a trail (<see cref="LandColumn.OnTrail"/>), so none cuts the way between two halls.
/// </summary>
internal static class UnderJungleMires
{
    private const int Salt = 0x6B51;

    private static readonly ushort TarBlock = ContentRegistry.RequireBlock("tar").Id;

    private static readonly GenerationalCache<(int X, int Z), MirePit?> Cache =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);

    private static readonly Func<(int X, int Z), MirePit?> BuildFor = static key => Build(key.X, key.Z);

    internal static void ResetCache() => Cache.Clear();

    /// <summary>The pit of a chunk column, or null.</summary>
    internal static MirePit? InColumn(int chunkX, int chunkZ) => Cache.GetOrAdd((chunkX, chunkZ), BuildFor);

    /// <summary>Whether the world column is a pit's.</summary>
    internal static bool Holds(int x, int z) =>
        InColumn(x >> Chunk.SizeShift, z >> Chunk.SizeShift) is { } pit && pit.DepthAt(x & Chunk.SizeMask, z & Chunk.SizeMask) > 0;

    /// <summary>What fills a pit.</summary>
    internal static ushort BlockOf(MirePit pit) => pit.Kind == MireKind.Tar ? TarBlock : MirePits.DeepMudBlock;

    private static MirePit? Build(int chunkX, int chunkZ)
    {
        var h = SplitMix64.Hash(chunkX, chunkZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(h, 0) >= UnderJungleConfig.MireChance) return null;
        var land = LandChunk.Get(chunkX, chunkZ);
        if (!land.AnyOpen) return null;
        for (var attempt = 0; attempt < MirePitConfig.Tries; attempt++)
            if (BuildAt(land, chunkX << Chunk.SizeShift, chunkZ << Chunk.SizeShift, SplitMix64.Mix(h + (ulong)attempt + 1)) is { } pit)
                return pit;
        return null;
    }

    private static MirePit? BuildAt(LandChunk land, int x0, int z0, ulong h)
    {
        var radius = MathUtils.Lerp(UnderJungleConfig.MinMireRadius, UnderJungleConfig.MaxMireRadius, SplitMix64.Unit(h, 0));
        var margin = (int)MathF.Ceiling(radius) + 1;
        var room = Chunk.Size - 2 * margin;
        var (mx, mz) = (margin + (int)(SplitMix64.Unit(h, 1) * room), margin + (int)(SplitMix64.Unit(h, 2) * room));
        var middle = land[mx, mz];
        var level = middle.Floor;
        var depths = MirePatch.Grow(x0, z0, mx, mz, level, radius, new LobedOutline(h, 3, MirePitConfig.Lobing),
            (x, z) => CanHold(land, x, z, level), (x, z) => land[x, z].Floor);
        if (depths == null) return null;
        var kind = middle.Thicket > UnderJungleConfig.MudThicket ? MireKind.DeepMud : MireKind.Tar;
        var min = kind == MireKind.Tar ? UnderJungleConfig.MinTarDepth : MirePitConfig.MudMinDepth;
        var reached = MirePatch.Deepen(depths, min, UnderJungleConfig.MaxMireDepth);
        return new MirePit(kind, x0 + mx, z0 + mz, level - 1, depths, reached, HasFind: false);
    }

    // Dry, whole ground off the trails at the pit's level, walled on all eight sides by such ground no lower and a block higher
    // at most, so the ground the land lays closes the pit all round
    private static bool CanHold(LandChunk land, int x, int z, int level)
    {
        if (x < 1 || z < 1 || x > Chunk.SizeMask - 1 || z > Chunk.SizeMask - 1 || land[x, z].Floor != level || land[x, z].OnTrail) return false;
        for (var nx = x - 1; nx <= x + 1; nx++)
        for (var nz = z - 1; nz <= z + 1; nz++)
        {
            var beside = land[nx, nz];
            if (!beside.IsOpen || beside.HasWater || beside.Burrowed || beside.Floor < level || beside.Floor > level + 1) return false;
        }
        return true;
    }
}
