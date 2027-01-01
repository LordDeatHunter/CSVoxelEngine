using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Ents;

/// <summary>
/// Where the forest ents stand (Dynamic worlds only): one hashed candidate per <see cref="ForestEntConfig.CellBlocks"/>
/// cell, a pure function of (cell, seed) like the igloos (<see cref="Igloos.IglooSites"/>). The hash rolls a few columns
/// inside the cell and the first that fits wins: in the forest, on dry level ground no cave opens, far from the spawn and
/// clear of every surface structure, waystone, waterfall and rock. A site writes no block: the ent that stands on it is a mob
/// (<c>Simulation/Ents/EntGrove</c>), and worldgen only keeps other trees off it (<see cref="IsNear"/>). So none of what a
/// verdict reads may read a tree. Cached (<see cref="GenerationalCache{TKey, TValue}"/>).
/// </summary>
public static class EntSites
{
    // The next structure salt after 0x5E89
    private const int Salt = 0x5E8A;
    private const int Cell = ForestEntConfig.CellBlocks;

    // How far a column keeps from its cell's edges, so what it keeps clear lies in its own cell
    private const int Margin = ForestEntConfig.LevelRadius + 1;

    private static readonly GenerationalCache<(int X, int Z), EntSite?> Cache =
        new(ForestEntConfig.SiteCacheCapacity, ForestEntConfig.SiteCacheGenerations);

    // A static field, not a lambda at the call site: a closure would allocate on every call
    private static readonly Func<(int X, int Z), EntSite?> BuildFor = static key => Build(key.X, key.Z);

    private static bool Active => ForestEntConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply(int, WorldGenProfile)"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The ent cell world column coordinate <paramref name="v"/> lies in.</summary>
    internal static int CellOf(int v) => (int)Math.Floor((double)v / Cell);

    /// <summary>The ent site of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or false when it holds none.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out EntSite site)
    {
        site = null!;
        if (!Active || Cache.GetOrAdd((cellX, cellZ), BuildFor) is not { } built) return false;
        site = built;
        return true;
    }

    /// <summary>Whether column (<paramref name="x"/>, <paramref name="z"/>) lies within
    /// <see cref="ForestEntConfig.TreeClearRadius"/> of an ent, where no other tree roots.</summary>
    internal static bool IsNear(int x, int z)
    {
        if (!TryGetSite(CellOf(x), CellOf(z), out var site)) return false;
        const int clear = ForestEntConfig.TreeClearRadius;
        return Math.Abs(site.X - x) <= clear && Math.Abs(site.Z - z) <= clear;
    }

    /// <summary>The ent site nearest column (<paramref name="x"/>, <paramref name="z"/>) among the cells within
    /// <paramref name="rings"/> rings of that column's own, or false when none of them holds one that
    /// <paramref name="skip"/> does not pass over.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out EntSite site, Func<EntSite, bool>? skip = null)
    {
        site = null!;
        var best = double.MaxValue;
        for (var cellX = CellOf(x) - rings; cellX <= CellOf(x) + rings; cellX++)
        for (var cellZ = CellOf(z) - rings; cellZ <= CellOf(z) + rings; cellZ++)
        {
            if (!TryGetSite(cellX, cellZ, out var candidate)) continue;
            var dx = (double)candidate.X - x;
            var dz = (double)candidate.Z - z;
            if (dx * dx + dz * dz >= best || skip?.Invoke(candidate) == true) continue;
            best = dx * dx + dz * dz;
            site = candidate;
        }
        return best < double.MaxValue;
    }

    private static EntSite? Build(int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        // The cell's one chance roll, so trying more columns never makes ents more common than their chance
        if (SplitMix64.Unit(hash, 0) >= ForestEntConfig.ForestChance) return null;
        const ulong span = Cell - 2 * Margin;
        for (var attempt = 0; attempt < ForestEntConfig.SiteAttempts; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt * 31UL);
            var x = cellX * Cell + Margin + (int)(SplitMix64.Mix(roll + 1) % span);
            var z = cellZ * Cell + Margin + (int)(SplitMix64.Mix(roll + 2) % span);
            if (Fits(x, z, out var ground))
                return new EntSite(cellX, cellZ, x, z, ground, (int)(SplitMix64.Mix(roll + 3) & 3));
        }
        return null;
    }

    // Cheapest first: the biome drops most columns
    private static bool Fits(int x, int z, out int ground)
    {
        ground = 0;
        const int spawn = ForestEntConfig.SpawnClearRadius;
        if ((long)x * x + (long)z * z < (long)spawn * spawn) return false;
        // Among trees, never out in one of the forest's glades
        if (TerrainGenerator.BiomeAt(x, z) != Biome.Forest
            || TerrainGenerator.ForestOpenness(x, z) > ForestEntConfig.MaxOpenness) return false;
        ground = RuinPlacement.HeightAt(x, z);
        return SurfaceClearance.Allows(ground, ForestEntConfig.CrownTop)
               && IsLevelAndDry(x, z, ground)
               && IsWholeGround(x, ground, z)
               && IsClear(x, z);
    }

    private static bool IsLevelAndDry(int x, int z, int ground)
    {
        const int radius = ForestEntConfig.LevelRadius;
        for (var dx = -radius; dx <= radius; dx += ForestEntConfig.SampleStep)
        for (var dz = -radius; dz <= radius; dz += ForestEntConfig.SampleStep)
        {
            if (dx * dx + dz * dz > radius * radius) continue;
            var height = RuinPlacement.HeightAt(x + dx, z + dz);
            if (Math.Abs(height - ground) > ForestEntConfig.MaxStep || TerrainGenerator.IsWaterColumn(x + dx, z + dz, height))
                return false;
        }
        return true;
    }

    // Soil under the trunk that no carver opens, as a tree's footing asks (Trees.TreeFooting)
    private static bool IsWholeGround(int x, int ground, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var li = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        if (column.DirtDepth[li] < 1) return false;
        if (WorldGenerationConfig.NoiseCavesEnabled && NoiseCaves.CarvesAt(x, ground, z, column, li)) return false;
        if (WorldGenerationConfig.WormCavesEnabled && WormCarver.CarvesAt(x, ground, z, column, li)) return false;
        return !SeaCliffCarver.CarvesAt(x, ground, z, column, li);
    }

    private static bool IsClear(int x, int z)
    {
        const int reach = ForestEntConfig.LevelRadius;
        int minX = x - reach, minZ = z - reach, maxX = x + reach, maxZ = z + reach;
        return !FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)
               && !SurfaceStructureFootprints.Meets(minX, minZ, maxX, maxZ)
               && !WaterfallSites.Meets(minX, minZ, maxX, maxZ)
               && !SpireFalls.Meets(minX, minZ, maxX, maxZ)
               && !MegaArchSites.Meets(minX, minZ, maxX, maxZ)
               && !Passages.MountainPassages.Meets(minX, minZ, maxX, maxZ)
               && !(WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ))
               && !HillOutcrops.IsNear(x, z)
               && !BigBoulders.IsNear(x, z)
               && !LeaningRockSites.IsNear(x, z, reach)
               && !DryTowerSites.IsNear(x, z, reach)
               && !CenoteGenerator.IsNear(x, z);
    }
}
