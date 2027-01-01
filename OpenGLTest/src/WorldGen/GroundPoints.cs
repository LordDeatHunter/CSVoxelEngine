using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.Karst;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Prows;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The generated ground height of single, scattered columns: exactly <see cref="ColumnCache.GetHeights"/>'s value, but
/// for the cost of the one point instead of the 256 of its chunk column. The verdicts of the underground sites (chambers,
/// dens, outposts, railway stations and lines) read the ground over thousands of points spread over kilometers before
/// the first chunk of a new place can be filled; whole columns made that take tens of seconds. A caller that reads a
/// footprint of neighboring points is better off with the column.
/// </summary>
internal static class GroundPoints
{
    private static readonly GenerationalCache<(int X, int Z), int> Cache =
        new(WorldGenerationConfig.GroundPointCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    // Never read: what KarstIslets.Gather fills
    [ThreadStatic] private static List<KarstIslet>? t_islets;

    private static readonly Func<(int X, int Z), int> BuildFor = static key => Build(key.X, key.Z);

    // TerrainGenerator.ComputeLowest per column
    private static readonly GenerationalCache<(int X, int Z), int> LowestCache =
        new(WorldGenerationConfig.GroundPointCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), int> BuildLowestFor = static key =>
    {
        WorldgenReads.Note();
        return TerrainGenerator.ComputeLowest(key.X, key.Z);
    };

    /// <summary>Drops every cached height; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        LowestCache.Clear();
    }

    /// <summary>
    /// Whether the generated ground of world column (<paramref name="x"/>, <paramref name="z"/>) stands at row
    /// <paramref name="y"/> or higher: what <see cref="HeightAt"/> answers, but a cover test under solid land, the common
    /// one, is settled without judging the waterfalls and rock forms round the column, which costs far more than its height.
    /// </summary>
    internal static bool IsAtLeast(int x, int z, int y)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return HeightAt(x, z) >= y;
        if (y <= WorldGenerationConfig.DynamicLowestGroundY) return true;
        if (ColumnCache.TryPeek(x >> Chunk.SizeShift, z >> Chunk.SizeShift, out var column))
            return HeightIn(column!.Heights, x, z) >= y;
        return (LowestCache.GetOrAdd((x, z), BuildLowestFor) >= y && !MayBeCutUnder(x, z, y)) || HeightAt(x, z) >= y;
    }

    /// <summary>A cheap first guess at <see cref="IsAtLeast"/>, from the bare land before any cut or rock form.</summary>
    internal static bool IsLandAtLeast(int x, int z, int y)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || y <= WorldGenerationConfig.DynamicLowestGroundY) return true;
        return ColumnCache.TryPeek(x >> Chunk.SizeShift, z >> Chunk.SizeShift, out var column)
            ? HeightIn(column!.Heights, x, z) >= y
            : LowestCache.GetOrAdd((x, z), BuildLowestFor) >= y;
    }

    /// <summary>Whether solid ground covers row <paramref name="y"/> of world column (<paramref name="x"/>,
    /// <paramref name="z"/>): <see cref="IsAtLeast"/>, but the rock over a mountain passage that runs by covers nothing under
    /// it, nor does a desert hollow's (<see cref="CoverTop"/>). What every underground site and tunnel asks.</summary>
    internal static bool Covers(int x, int z, int y) => IsAtLeast(x, z, y) && y <= CoverTop(x, z, y);

    /// <summary>The row an underground site near column (<paramref name="x"/>, <paramref name="z"/>) must keep its cover
    /// under: <paramref name="ground"/>, or the lower floor of a mountain passage or desert hollow near by.</summary>
    internal static int CoverTop(int x, int z, int ground)
    {
        if (ground > MountainPassages.LowestGroundY) ground = MountainPassages.CoverTop(x, z, ground);
        return DesertHollowSites.CoverTop(x, z, ground);
    }

    // Whether one of the cuts ComputeLowest leaves out could take column (x, z) under row y. A waterfall's slot is cut a
    // little under its water, which stands at the sea level or over it, and no anomaly digs under its lowest sinkhole floor
    private static bool MayBeCutUnder(int x, int z, int y) =>
        (y > WorldGenerationConfig.SeaLevel - BigWaterConfig.WaterfallSlotDepth
         && (WaterfallSites.TryGetAt(x, z, out _) || SpireFalls.TryGetAt(x, z, out _)))
        || (y > AnomalyConfig.SinkholeMinFloorY && AnomalySites.Meets(x, z, x, z)) || DesertSinkholes.MayLower(x, z)
        || (y > MountainPassages.LowestGroundY && MountainPassages.Meets(x, z, x, z)) || DesertHollowSites.Meets(x, z, x, z);

    /// <summary>The generated ground height of world column (<paramref name="x"/>, <paramref name="z"/>).</summary>
    internal static int HeightAt(int x, int z) =>
        ColumnCache.TryPeek(x >> Chunk.SizeShift, z >> Chunk.SizeShift, out var column)
            ? HeightIn(column!.Heights, x, z)
            : Cache.GetOrAdd((x, z), BuildFor);

    private static int Build(int x, int z)
    {
        if (!FormsMayReach(x, z))
        {
            WorldgenReads.Note();
            if (TerrainGenerator.TryComputePoint(x, z, out var height)) return height;
        }
        return HeightIn(ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift), x, z);
    }

    private static int HeightIn(int[] heights, int x, int z) =>
        heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];

    // Whether any pass TerrainGenerator.Compute folds into a finished chunk column could raise or lower column (x, z). Each
    // writes only the columns inside its sites' own boxes, so the column's own box is what they are asked. A pass added
    // there needs its lookup here
    private static bool FormsMayReach(int x, int z) =>
        SpireSites.Meets(x, z, x, z) || MegaArchSites.Meets(x, z, x, z) || MonolithSites.Meets(x, z, x, z)
        || ScorchForms.Meets(x, z, x, z) || AnomalySites.Meets(x, z, x, z) || DesertRockSites.Meets(x, z, x, z)
        || LeaningRockSites.Meets(x, z, x, z) || DryTowerSites.Meets(x, z, x, z) || CliffProwSites.Meets(x, z, x, z) || KarstIsletAt(x, z)
        || DesertSinkholes.MayLower(x, z) || MountainPassages.Meets(x, z, x, z) || DesertHollowSites.Meets(x, z, x, z);

    private static bool KarstIsletAt(int x, int z)
    {
        var islets = t_islets ??= [];
        islets.Clear();
        return KarstIslets.Gather(x, z, x, z, islets);
    }
}
