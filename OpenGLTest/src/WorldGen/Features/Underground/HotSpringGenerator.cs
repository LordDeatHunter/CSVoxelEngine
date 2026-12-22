using System;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Hot springs: a small pond in a cold biome whose water never freezes, steaming where it meets
/// the cold air. Decided per 2^<see cref="WorldFeatureConfig.SpringCellShift"/>-block cell from
/// a pure hash of (cell, seed) and <see cref="TerrainGenerator.ColdWeight"/> at the site's center,
/// so the carve, the freeze exemption, the far LOD's water and the steam vents all read the same
/// site. The pond's surface comes from the center's <see cref="TerrainGenerator.LandHeight"/>, so
/// it is one flat level across the disc instead of following the ground.
/// </summary>
public static class HotSpringGenerator
{
    // The spring a cell holds: its center column and its water's level, or a default with Exists false
    private readonly record struct Spring(bool Exists, int X, int Z, int Level);

    // A center's verdict reads the land under it, far too much to ask again for each of a chunk's columns
    private static readonly GenerationalCache<(int X, int Z), Spring> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), Spring> BuildFor = static cell => Build(cell.X, cell.Z);

    /// <summary>Drops every cached spring (<see cref="WorldSeed.Apply(int, WorldGenProfile)"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>
    /// Whether the column (x, z) is inside a spring's disc, and the spring's own water level: the
    /// center column's land height less one. A pure function of (x, z) and the seed.
    /// </summary>
    public static bool TryGetSite(int x, int z, out int level)
    {
        level = 0;
        var radius = WorldFeatureConfig.SpringRadius;
        var shift = WorldFeatureConfig.SpringCellShift;
        for (var cellX = (x - radius) >> shift; cellX <= (x + radius) >> shift; cellX++)
        for (var cellZ = (z - radius) >> shift; cellZ <= (z + radius) >> shift; cellZ++)
        {
            var spring = SpringOf(cellX, cellZ);
            if (!spring.Exists) continue;
            var dx = x - spring.X;
            var dz = z - spring.Z;
            if (dx * dx + dz * dz > radius * radius) continue;
            level = spring.Level;
            return true;
        }
        return false;
    }

    /// <summary>Whether the column (x, z) is inside a spring's disc.</summary>
    public static bool IsSite(int x, int z) => TryGetSite(x, z, out _);

    /// <summary>Whether any spring's disc can meet the inclusive world box: a worldgen anomaly keeps clear of them, and a
    /// chunk column it is false for asks none of its columns.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        var radius = WorldFeatureConfig.SpringRadius;
        var shift = WorldFeatureConfig.SpringCellShift;
        for (var cellX = (minX - radius) >> shift; cellX <= (maxX + radius) >> shift; cellX++)
        for (var cellZ = (minZ - radius) >> shift; cellZ <= (maxZ + radius) >> shift; cellZ++)
        {
            var spring = SpringOf(cellX, cellZ);
            if (spring.Exists && spring.X >= minX - radius && spring.X <= maxX + radius
                && spring.Z >= minZ - radius && spring.Z <= maxZ + radius) return true;
        }
        return false;
    }

    private static Spring SpringOf(int cellX, int cellZ) => Cache.GetOrAdd((cellX, cellZ), BuildFor);

    // A cell's spring: its center column (jittered inside the cell), gated on the center's climate being cold enough
    // (WorldFeatureConfig.SpringMinCold)
    private static Spring Build(int cellX, int cellZ)
    {
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ 0x5F1D);
        if ((SplitMix64.Mix(h) >> 40) * (1f / (1 << 24)) >= WorldFeatureConfig.SpringChance) return default;

        var span = (ulong)(1 << WorldFeatureConfig.SpringCellShift);
        var x = (cellX << WorldFeatureConfig.SpringCellShift) + (int)(SplitMix64.Mix(h + 1) % span);
        var z = (cellZ << WorldFeatureConfig.SpringCellShift) + (int)(SplitMix64.Mix(h + 2) % span);
        var radius = WorldFeatureConfig.SpringRadius;
        if (FeatureExclusion.Intersects(x - radius, z - radius, x + radius, z + radius)
            || VoxelEngine.WorldGen.Volcanoes.VolcanoSites.IntersectsConeDisc(x, z, radius)) return default;
        if (TerrainGenerator.ColdWeight(x, z) < WorldFeatureConfig.SpringMinCold) return default;
        // A spring is a land feature: a cold ocean column would dig the sea floor
        var land = TerrainGenerator.LandHeight(x, z, out var biome, out _, out _, out _);
        return biome == Biome.Ocean ? default : new Spring(true, x, z, (int)land - 1);
    }
}
