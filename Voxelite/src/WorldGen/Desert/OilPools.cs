using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// The desert's oil pools: small, irregular <see cref="BowlPool"/>s of oil standing in dips between the dunes or on the
/// flats, at most one per 2^<see cref="OilPoolConfig.CellShift"/>-block cell, rolled from a pure hash of (cell, seed) and
/// cached per cell, so the carve, the fill, the dressing, the far LOD and <c>/locate oil</c> all read the same site.
/// A site stands well inside a desert (<see cref="OilPoolConfig.MinDesertWeight"/>), never within
/// <see cref="OilPoolConfig.SpawnClearance"/> of the spawn, clear of the big features and of the desert's other landmarks
/// (<see cref="DesertLandmarks"/>), and off every sea, lake and river (<see cref="BowlPool.IsDryLand"/>). Its
/// level is the lowest ground round the oil, so the oil sits flush: it never spills downhill or hangs in the air.
/// Dynamic worlds only.
/// </summary>
public static class OilPools
{
    private const int Salt = 0x011B;
    private const int RimSalt = 0x011C;

    /// <summary>The oil block the pools hold.</summary>
    public static readonly ushort OilBlock = ContentRegistry.RequireBlock("oil").Id;

    /// <summary>The bowl shape of a pool (<see cref="BowlPool"/>), from <see cref="OilPoolConfig"/>.</summary>
    internal static readonly BowlPoolShape Shape = new(
        OilPoolConfig.MinRadius, OilPoolConfig.MaxRadius, OilPoolConfig.SizeSkew, OilPoolConfig.Lobing,
        OilPoolConfig.RimJitter, OilPoolConfig.DepthBase, OilPoolConfig.DepthPerRadius, OilPoolConfig.MaxDepth,
        OilPoolConfig.TwinChance, OilPoolConfig.TwinMinShare, OilPoolConfig.TwinShareSpan, OilPoolConfig.TwinMinOffset,
        OilPoolConfig.TwinOffsetSpan, OilPoolConfig.BankWidth, OilPoolConfig.BankPerRadius, OilPoolConfig.BankSlope,
        OilPoolConfig.ShrinkStep, RimSalt);

    private static readonly int MaxReach = Shape.MaxReach;

    private static readonly GenerationalCache<(int X, int Z), BowlPool?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), BowlPool?> BuildFor = static cell => Build(cell.X, cell.Z);

    /// <summary>Whether this world lays oil pools: a Dynamic one with the feature switched on.</summary>
    public static bool Active => OilPoolConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached pool (<see cref="WorldSeed.Apply(int, WorldGenProfile)"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The pool the 2^<see cref="OilPoolConfig.CellShift"/>-block cell (cellX, cellZ) holds, or null. A pure
    /// function of the cell and the seed.</summary>
    public static BowlPool? SiteInCell(int cellX, int cellZ) => Active ? Cache.GetOrAdd((cellX, cellZ), BuildFor) : null;

    /// <summary>The pool whose footprint (oil and bank) holds the column (x, z), if any. A pure function of (x, z) and the
    /// seed.</summary>
    public static bool TryGetSite(int x, int z, out BowlPool site)
    {
        site = null!;
        if (!Active) return false;
        const int shift = OilPoolConfig.CellShift;
        for (var cellX = (x - MaxReach) >> shift; cellX <= (x + MaxReach) >> shift; cellX++)
        for (var cellZ = (z - MaxReach) >> shift; cellZ <= (z + MaxReach) >> shift; cellZ++)
        {
            var pool = SiteInCell(cellX, cellZ);
            if (pool is null || Math.Abs(x - pool.X) > pool.Reach || Math.Abs(z - pool.Z) > pool.Reach
                || !pool.InFootprint(x, z)) continue;
            site = pool;
            return true;
        }
        return false;
    }

    /// <summary><see cref="TryGetSite"/>, but never a pool a desert hollow swallows, of which nothing is written. Only for what
    /// writes or reads the written world: the hollows ask landforms whose verdicts measure the ground with its pools.</summary>
    public static bool TryGetWritten(int x, int z, out BowlPool site) => TryGetSite(x, z, out site) && !InHollow(site);

    /// <summary>The pool nearest column (x, z) among the cells within <paramref name="rings"/> rings of its own, or false
    /// when none of them holds one (every world but a Dynamic one).</summary>
    public static bool TryFindNearest(int x, int z, int rings, out BowlPool site)
    {
        site = null!;
        const int shift = OilPoolConfig.CellShift;
        var best = double.MaxValue;
        for (var cellX = (x >> shift) - rings; cellX <= (x >> shift) + rings; cellX++)
        for (var cellZ = (z >> shift) - rings; cellZ <= (z >> shift) + rings; cellZ++)
        {
            if (SiteInCell(cellX, cellZ) is not { } pool || InHollow(pool)) continue;
            var dx = (double)pool.X - x;
            var dz = (double)pool.Z - z;
            if (dx * dx + dz * dz >= best) continue;
            best = dx * dx + dz * dz;
            site = pool;
        }
        return site != null;
    }

    /// <summary>Whether the column (x, z) holds a pool's oil.</summary>
    public static bool IsOil(int x, int z) => TryGetWritten(x, z, out var site) && site.IsFluid(x, z);

    /// <summary>Whether any pool's footprint (oil and bank) can meet the inclusive world box: a chunk column it is false
    /// for asks none of its columns, and a feature that must keep off a pool asks it once.</summary>
    public static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        const int shift = OilPoolConfig.CellShift;
        for (var cellX = (minX - MaxReach) >> shift; cellX <= (maxX + MaxReach) >> shift; cellX++)
        for (var cellZ = (minZ - MaxReach) >> shift; cellZ <= (maxZ + MaxReach) >> shift; cellZ++)
        {
            var pool = SiteInCell(cellX, cellZ);
            if (pool is not null && pool.X + pool.Reach >= minX && pool.X - pool.Reach <= maxX
                && pool.Z + pool.Reach >= minZ && pool.Z - pool.Reach <= maxZ) return true;
        }
        return false;
    }

    // Whether a desert hollow swallows the pool
    private static bool InHollow(BowlPool pool) =>
        DesertHollowSites.Meets(pool.X - pool.Reach, pool.Z - pool.Reach, pool.X + pool.Reach, pool.Z + pool.Reach);

    // A cell's pool: its center jittered inside the cell, deep in a desert and away from the spawn, then fitted to the
    // ground round it
    private static BowlPool? Build(int cellX, int cellZ)
    {
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(h, 0) >= OilPoolConfig.Chance) return null;
        const ulong span = 1UL << OilPoolConfig.CellShift;
        var x = (cellX << OilPoolConfig.CellShift) + (int)(SplitMix64.Mix(h + 1) % span);
        var z = (cellZ << OilPoolConfig.CellShift) + (int)(SplitMix64.Mix(h + 2) % span);
        if (TerrainGenerator.BiomeWeights(x, z, out _, out var desertWeight) != Biome.Desert
            || desertWeight < OilPoolConfig.MinDesertWeight) return null;
        return BowlPool.TryBuild(x, z, SplitMix64.Mix(h + 3), Shape, Refused);
    }

    // A footprint near the spawn, the big features or another desert landmark is refused whatever its size
    private static bool Refused(BowlPool site) => DesertLandmarks.Crowd(site.X, site.Z, site.Reach);
}
