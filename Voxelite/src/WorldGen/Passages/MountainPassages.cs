using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>
/// Mountain passages (Dynamic worlds only): wide open ways through a mountain, daylight at both ends, their floor at the
/// level of the land outside. At most one per <see cref="PassageConfig.CellBlocks"/> cell, laid by
/// <see cref="PassageFinder"/> where the finished land is thinnest at floor height, whatever raised it. The verdict reads the
/// land height, the water and the other features' verdicts, none of which ever reads a passage, so any later feature may ask
/// for one (<see cref="Meets"/>). <see cref="PassageColumns"/> cuts them. A pure function of position and the seed.
/// </summary>
internal static class MountainPassages
{
    private static readonly GenerationalCache<(int X, int Z), MountainPassage?> Cache =
        new(PassageConfig.CacheCapacity, PassageConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), MountainPassage?> BuildFor = PassageFinder.Build;

    /// <summary>No passage's floor lies lower, nor the ground it takes down in front of a mouth: both feet stand over the sea
    /// (<see cref="PassageFinder"/>).</summary>
    internal const int LowestGroundY = WorldGenerationConfig.SeaLevel + 1;

    /// <summary>Whether passages generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => PassageConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached verdict of cell (gx, gz): its passage, or null.</summary>
    internal static MountainPassage? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every passage whose box meets the inclusive world box; false when none does.</summary>
    internal static bool Gather(int minX, int minZ, int maxX, int maxZ, List<MountainPassage> into)
    {
        if (!Active) return false;
        CellsOf(minX, minZ, maxX, maxZ, out var x0, out var z0, out var x1, out var z1);
        for (var gx = x0; gx <= x1; gx++)
        for (var gz = z0; gz <= z1; gz++)
            if (SiteAt(gx, gz) is { } site && site.Meets(minX, minZ, maxX, maxZ)) into.Add(site);
        return into.Count > 0;
    }

    /// <summary>Whether any passage's box meets the inclusive world box: the gate that keeps another feature off.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ) => TryLowestFloor(minX, minZ, maxX, maxZ, out _);

    /// <summary>The row an underground site near column (<paramref name="x"/>, <paramref name="z"/>) must keep its cover
    /// under: <paramref name="ground"/>, or the floor of a passage that runs by.</summary>
    internal static int CoverTop(int x, int z, int ground)
    {
        const int gap = PassageConfig.UndergroundGap;
        return TryLowestFloor(x - gap, z - gap, x + gap, z + gap, out var floor) ? Math.Min(ground, floor) : ground;
    }

    /// <summary>Whether a trunk at column (<paramref name="x"/>, <paramref name="z"/>) would stand in the open way up to a
    /// passage's mouth; the rock over it grows its trees like any other.</summary>
    internal static bool ClearsTree(int x, int z)
    {
        if (!Active) return false;
        CellsOf(x, z, x, z, out var x0, out var z0, out var x1, out var z1);
        for (var gx = x0; gx <= x1; gx++)
        for (var gz = z0; gz <= z1; gz++)
            if (SiteAt(gx, gz) is { } site && site.Meets(x, z, x, z) && site.IsApproach(x, z)) return true;
        return false;
    }

    private static bool TryLowestFloor(int minX, int minZ, int maxX, int maxZ, out int floor)
    {
        floor = int.MaxValue;
        if (!Active) return false;
        CellsOf(minX, minZ, maxX, maxZ, out var x0, out var z0, out var x1, out var z1);
        for (var gx = x0; gx <= x1; gx++)
        for (var gz = z0; gz <= z1; gz++)
            if (SiteAt(gx, gz) is { } site && site.Meets(minX, minZ, maxX, maxZ)) floor = Math.Min(floor, site.LowestFloor);
        return floor != int.MaxValue;
    }

    private static void CellsOf(int minX, int minZ, int maxX, int maxZ, out int x0, out int z0, out int x1, out int z1)
    {
        const int cell = PassageConfig.CellBlocks;
        TerrainSites.CellRange(minX, cell, MountainPassage.MaxReach, out x0, out _);
        TerrainSites.CellRange(minZ, cell, MountainPassage.MaxReach, out z0, out _);
        TerrainSites.CellRange(maxX, cell, MountainPassage.MaxReach, out _, out x1);
        TerrainSites.CellRange(maxZ, cell, MountainPassage.MaxReach, out _, out z1);
    }
}
