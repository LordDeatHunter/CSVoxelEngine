using System;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Big lone boulders (Dynamic only): angular, faceted rocks from knee-high stones to rare house-sized giants, sunk into
/// the ground, alone or a big one with up to <see cref="BoulderConfig.BigBoulderMaxSatellites"/> smaller ones beside it,
/// now and then standing in a lake's or river's shallows. One candidate cluster per
/// <see cref="BoulderConfig.BigBoulderCellBlocks"/> cell (<see cref="TerrainSites.TryRoll"/>), kept with
/// <see cref="BoulderConfig.BigBoulderChance"/> times its biome's share (common in the temperate grass and wood, rare on
/// the desert's rock and none on the ocean), off the spawn clearing and every excluded, structure, waterfall, cenote,
/// sinkhole, jungle shaft and hill outcrop footprint. An accepted cluster's rock is voxelized whole
/// (<see cref="BoulderShape"/>) and cached as a <see cref="BoulderSite"/>, so every chunk it reaches stamps the same cells
/// (<see cref="BigBoulderStamp"/>). Tree trunks, fallen logs and the small boulders keep clear of one (<see cref="IsNear"/>).
/// Every value is a pure function of position and seed: a verdict reads the column heights, the biome, the water and the
/// structure footprints, never a tree.
/// </summary>
internal static class BigBoulders
{
    private const int Salt = 0x42424C44; // "BBLD"

    private static readonly GenerationalCache<(int X, int Z), BoulderSite> Cache =
        new(BoulderConfig.BigBoulderCacheCapacity, BoulderConfig.BigBoulderCacheGenerations);

    private static readonly Func<(int X, int Z), BoulderSite> BuildSiteFor = BuildSite;

    /// <summary>How far (blocks) a cluster's cell can lie from its cell's roll center on either axis.</summary>
    internal static int Reach => BoulderShape.MaxReach;

    private static bool Enabled => BoulderConfig.BigBouldersEnabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached verdict of cell (gx, gz); <see cref="BoulderSite.None"/> off the roll or in a Legacy world.</summary>
    internal static BoulderSite SiteAt(int gx, int gz)
    {
        if (!Enabled || !Rolls(gx, gz)) return BoulderSite.None;
        return Cache.GetOrAdd((gx, gz), BuildSiteFor);
    }

    /// <summary>
    /// Whether column (x, z) lies within <see cref="BoulderConfig.BigBoulderClearance"/> of a column a boulder covers: the
    /// gate that keeps a tree trunk (<see cref="TreeGenerator.TryGetSite"/>), a fallen log and a small boulder off the
    /// rock. False in a Legacy world.
    /// </summary>
    internal static bool IsNear(int x, int z)
    {
        if (!Enabled) return false;
        const int cell = BoulderConfig.BigBoulderCellBlocks;
        var reach = Reach + BoulderConfig.BigBoulderClearance;
        TerrainSites.CellRange(x, cell, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, cell, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
            if (SiteAt(gx, gz).Keeps(x, z))
                return true;
        return false;
    }

    /// <summary>The cell range whose clusters can reach the block box [minX, maxX] x [minZ, maxZ].</summary>
    internal static void CellsReaching(int minX, int minZ, int maxX, int maxZ, out int minGx, out int maxGx,
        out int minGz, out int maxGz)
    {
        const int cell = BoulderConfig.BigBoulderCellBlocks;
        TerrainSites.CellRange((minX + maxX) * 0.5f, cell, (maxX - minX) * 0.5f + Reach, out minGx, out maxGx);
        TerrainSites.CellRange((minZ + maxZ) * 0.5f, cell, (maxZ - minZ) * 0.5f + Reach, out minGz, out maxGz);
    }

    /// <summary>A cluster's share of <see cref="BoulderConfig.BigBoulderChance"/> by its center's biome.</summary>
    internal static float BiomeShare(Biome biome) => biome switch
    {
        Biome.Forest or Biome.Taiga => 1f,
        Biome.Steppe => 0.9f,
        Biome.Savanna => 0.7f,
        Biome.Jungle or Biome.Frozen => 0.55f,
        Biome.Charred => 0.4f,
        Biome.Swamp => 0.3f,
        Biome.Desert => 0.22f,
        _ => 0f,
    };

    // The cheap first gate: the cell's roll against the highest share (every biome's chance is at most it)
    private static bool Rolls(int gx, int gz) =>
        SplitMix64.Unit(SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ Salt), 0) < BoulderConfig.BigBoulderChance;

    /// <summary>
    /// The verdict of cell (gx, gz): a rolled candidate whose center lies out of the spawn clearing and every excluded
    /// footprint, kept with its biome's share, then voxelized (<see cref="BoulderShape.Build"/>, which drops a rock that
    /// would hang over a drop, stand in deep or ocean water or in lava).
    /// </summary>
    private static BoulderSite BuildSite((int X, int Z) cell)
    {
        if (!TerrainSites.TryRoll(cell.X, cell.Z, BoulderConfig.BigBoulderCellBlocks, Salt, BoulderConfig.BigBoulderChance,
                1f, out var hash, out var fx, out var fz, out _))
            return BoulderSite.None;
        var x = (int)MathF.Floor(fx);
        var z = (int)MathF.Floor(fz);
        var clear = BoulderConfig.BigBoulderSpawnClearRadius + Reach;
        if ((long)x * x + (long)z * z < (long)clear * clear) return BoulderSite.None;

        var biome = TerrainGenerator.BiomeAt(x, z);
        if (SplitMix64.Unit(hash, 0) >= BoulderConfig.BigBoulderChance * BiomeShare(biome)) return BoulderSite.None;

        var reach = Reach;
        if (FeatureExclusion.IntersectsDisc(x, z, reach)
            || Passages.MountainPassages.Meets(x - reach, z - reach, x + reach, z + reach)
            || SurfaceStructureFootprints.Meets(x - reach, z - reach, x + reach, z + reach)
            || WaterfallSites.Meets(x - reach, z - reach, x + reach, z + reach)
            || HillOutcrops.IsNear(x, z)
            || LeaningRockSites.IsNear(x, z, LeaningRockConfig.ScatterClearance)
            || DryTowerSites.IsNear(x, z, DryTowerConfig.ScatterClearance)
            || RangeSites.IsRangeNear(x, z, reach)
            || CenoteGenerator.IsNear(x, z)
            || DesertSinkholes.IsNear(x, z)
            || DesertHollows.DesertHollowSites.Meets(x - reach, z - reach, x + reach, z + reach)
            || SaltFlats.Meets(x - reach, z - reach, x + reach, z + reach)
            || JungleShafts.IntersectsDisc(x, z, reach))
            return BoulderSite.None;
        return BoulderShape.Build(hash, x, z, biome);
    }
}
