using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Karst;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Prows;

/// <summary>
/// Where a Dynamic world's cliff prows (<see cref="CliffProw"/>) stand: at most one per
/// <see cref="CliffProwConfig.CellBlocks"/> cell, on the best wall edge <see cref="CliffProwScan"/> finds there, whatever
/// mountain the wall belongs to, clear of every other big form, waterfall, spring, trail and the funky terrain. The verdict
/// reads <see cref="TerrainGenerator.LandHeight(float, float, out CraggyColumn)"/>, which holds no prow (they are folded in
/// after it), and the other features' verdicts, none of which asks for a prow. A pure function of the cell and the seed,
/// cached per cell; ruins, towers, bamboo groves and mires keep clear of a prow in turn (<see cref="Meets"/>).
/// </summary>
internal static class CliffProwSites
{
    private static readonly GenerationalCache<(int X, int Z), CliffProw?> Cache =
        new(CliffProwConfig.CacheCapacity, CliffProwConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), CliffProw?> BuildFor = static cell => CliffProwScan.Find(cell.X, cell.Z);

    [ThreadStatic] private static List<CliffProw>? t_met;
    [ThreadStatic] private static List<KarstIslet>? t_islets;

    /// <summary>Whether prows generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => CliffProwConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached prow of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static CliffProw? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every prow whose box meets the inclusive world box; false when none does.</summary>
    internal static bool Gather(int minX, int minZ, int maxX, int maxZ, List<CliffProw> into)
    {
        if (!Active) return false;
        var before = into.Count;
        const int cell = CliffProwConfig.CellBlocks;
        // A root keeps CellMargin inside its cell
        var reach = CliffProw.MaxExtent - CliffProwConfig.CellMargin;
        for (var gx = FloorDiv(minX - reach, cell); gx <= FloorDiv(maxX + reach, cell); gx++)
        for (var gz = FloorDiv(minZ - reach, cell); gz <= FloorDiv(maxZ + reach, cell); gz++)
            if (SiteAt(gx, gz) is { } prow && prow.Meets(minX, minZ, maxX, maxZ)) into.Add(prow);
        return into.Count > before;
    }

    /// <summary>Whether any prow's box meets the inclusive world box.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        var met = t_met ??= [];
        met.Clear();
        return Gather(minX, minZ, maxX, maxZ, met);
    }

    /// <summary>The tree gate's hook (<see cref="TreeGenerator"/>): <see cref="CliffProw.ClearsTree"/> of any prow here.</summary>
    internal static bool ClearsTree(int x, int z, float relativeHash)
    {
        var met = t_met ??= [];
        met.Clear();
        if (!Gather(x, z, x, z, met)) return false;
        foreach (var prow in met)
            if (prow.ClearsTree(x, z, relativeHash)) return true;
        return false;
    }

    /// <summary>Whether the prow's box misses every other form and pool, the landmarks by
    /// <see cref="CliffProwConfig.LandmarkGap"/> more, and the funky terrain.</summary>
    internal static bool IsClear(CliffProw prow)
    {
        var (minX, minZ, maxX, maxZ) = prow.Box;
        const int gap = CliffProwConfig.LandmarkGap;
        var islets = t_islets ??= [];
        islets.Clear();
        return !FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)
               && !FunkyTerrain.Reshapes(minX, minZ, maxX, maxZ, CliffProwConfig.FunkySampleBlocks)
               && !AnomalySites.SmallWaterMeets(minX, minZ, maxX, maxZ)
               && !SpireSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
               && !MegaArchSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
               && !MonolithSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
               && !AnomalySites.Meets(minX, minZ, maxX, maxZ)
               && !DesertRockSites.Meets(minX, minZ, maxX, maxZ)
               && !MountainPassages.Meets(minX, minZ, maxX, maxZ)
               && !SeaCliffSites.Meets(minX, minZ, maxX, maxZ)
               && !KarstIslets.Gather(minX, minZ, maxX, maxZ, islets)
               && !SpireFalls.Meets(minX, minZ, maxX, maxZ)
               && !WaterfallSites.Meets(minX, minZ, maxX, maxZ);
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
