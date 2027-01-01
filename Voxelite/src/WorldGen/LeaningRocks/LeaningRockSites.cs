using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Karst;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Prows;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.LeaningRocks;

/// <summary>
/// Where a Dynamic world's giant leaning rocks (<see cref="LeaningRock"/>) stand: flat, dry, open grassland (the steppe, the
/// savanna and the forest's open stretches). One candidate per <see cref="LeaningRockConfig.CellBlocks"/> cell, rolled with
/// <see cref="LeaningRockConfig.Chance"/>, is tried at up to <see cref="LeaningRockConfig.SpotTries"/> spots of the cell, the
/// first that holds the large rock kept. A smaller rock leaning the same way stands beside most.
/// <para>
/// The sites give way to every other landform (<see cref="Clear"/>); ruins and battle towers keep out of their boxes in turn
/// and trees, boulders, logs, outcrops and forest ents off the rock itself (<see cref="IsNear"/>). The verdict reads only the
/// column functions and those landforms' verdicts, none of which reads a column this feature shapes (they measure the probe
/// columns, computed without it), so the column pass (<see cref="LeaningRockColumns"/>) can ask. A pure function of the cell
/// and the seed, cached per cell.
/// </para>
/// </summary>
internal static class LeaningRockSites
{
    private const int Salt = 0x4C45414E; // "LEAN"

    private static readonly GenerationalCache<(int X, int Z), LeaningRockSite?> Cache =
        new(LeaningRockConfig.CacheCapacity, LeaningRockConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), LeaningRockSite?> BuildFor = Build;

    /// <summary>Whether leaning rocks generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => LeaningRockConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached site of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static LeaningRockSite? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every site whose box meets the inclusive world box; false when none does.</summary>
    internal static bool SitesMeeting(int minX, int minZ, int maxX, int maxZ, List<LeaningRockSite> into)
    {
        if (!Active) return false;
        var found = false;
        CellsReaching(minX, minZ, maxX, maxZ, 0f, out var minGx, out var maxGx, out var minGz, out var maxGz);
        for (var gx = minGx; gx <= maxGx; gx++)
        for (var gz = minGz; gz <= maxGz; gz++)
        {
            if (SiteAt(gx, gz) is not { } site || !site.Meets(minX, minZ, maxX, maxZ)) continue;
            into.Add(site);
            found = true;
        }
        return found;
    }

    /// <summary>Whether any site's box meets the inclusive world box (a ruin or a tower keeps clear of them).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        CellsReaching(minX, minZ, maxX, maxZ, 0f, out var minGx, out var maxGx, out var minGz, out var maxGz);
        for (var gx = minGx; gx <= maxGx; gx++)
        for (var gz = minGz; gz <= maxGz; gz++)
            if (SiteAt(gx, gz)?.Meets(minX, minZ, maxX, maxZ) == true) return true;
        return false;
    }

    /// <summary>Whether column (x, z) lies on, under or within <paramref name="margin"/> blocks of a rock: what keeps a
    /// tree's crown, a boulder and a log off it, without clearing the open ground round it.</summary>
    internal static bool IsNear(int x, int z, float margin)
    {
        if (!Active) return false;
        CellsReaching(x, z, x, z, margin, out var minGx, out var maxGx, out var minGz, out var maxGz);
        for (var gx = minGx; gx <= maxGx; gx++)
        for (var gz = minGz; gz <= maxGz; gz++)
            if (SiteAt(gx, gz)?.IsNear(x, z, margin) == true) return true;
        return false;
    }

    private static void CellsReaching(int minX, int minZ, int maxX, int maxZ, float margin, out int minGx, out int maxGx,
        out int minGz, out int maxGz)
    {
        const int cell = LeaningRockConfig.CellBlocks;
        TerrainSites.CellRange((minX + maxX) * 0.5f, cell, (maxX - minX) * 0.5f + LeaningRockConfig.Reach + margin,
            out minGx, out maxGx);
        TerrainSites.CellRange((minZ + maxZ) * 0.5f, cell, (maxZ - minZ) * 0.5f + LeaningRockConfig.Reach + margin,
            out minGz, out maxGz);
    }

    // The uncached verdict of a cell (see the class summary)
    private static LeaningRockSite? Build((int X, int Z) cell)
    {
        const int size = LeaningRockConfig.CellBlocks;
        const int margin = LeaningRockConfig.CellMargin;
        const int span = size - 2 * margin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= LeaningRockConfig.Chance) return null;

        for (var t = 0; t < LeaningRockConfig.SpotTries; t++)
        {
            var spot = SplitMix64.Mix(hash + (ulong)t * 0x9E3779B97F4A7C15UL);
            var cx = cell.X * size + margin + SplitMix64.Unit(spot, 1) * span;
            var cz = cell.Z * size + margin + SplitMix64.Unit(spot, 2) * span;
            if (!IsPlain(cx, cz)) continue;
            var angle = SplitMix64.Unit(spot, 3) * MathF.Tau;
            if (TryRock(cx, cz, angle, 1f, SplitMix64.Mix(spot + 1)) is not { } main) continue;
            var alone = new LeaningRockSite([main]);
            if (!Clear(alone)) continue;
            if (SplitMix64.Unit(spot, 4) >= LeaningRockConfig.CompanionChance) return alone;
            for (var k = 0; k < LeaningRockConfig.CompanionTries; k++)
            {
                if (Companion(main, cx, cz, angle, SplitMix64.Mix(spot + 2 + (ulong)k)) is not { } lesser) continue;
                if (Clear(new LeaningRockSite([lesser]))) return new LeaningRockSite([main, lesser]);
            }
            return alone;
        }
        return null;
    }

    // Open grassland out of the spawn clearing, below the snow, off the Charred province, and flat well past the rock
    private static bool IsPlain(float x, float z)
    {
        const float clear = LeaningRockConfig.SpawnClearRadius + LeaningRockConfig.Reach;
        if (x * x + z * z < clear * clear) return false;
        var biome = TerrainGenerator.BiomeWeights(x, z, out var ocean, out _);
        if (biome is not (Biome.Steppe or Biome.Savanna or Biome.Forest)) return false;
        if (biome == Biome.Forest && TerrainGenerator.ForestOpenness(x, z) < LeaningRockConfig.MinOpenness) return false;
        if (TerrainGenerator.ColdWeight(x, z) >= WorldGenerationConfig.SnowColdThreshold) return false;
        if (BiomeClassifier.VolcanicProvince(x, z, ocean) > WorldGenerationConfig.VolcanicClassifyThreshold * 0.8f)
            return false;
        var ground = TerrainGenerator.LandHeightAt(x, z);
        const float ring = LeaningRockConfig.MaxHeight / LeaningRockConfig.MaxSlope * 0.5f + LeaningRockConfig.PlainRing;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, ring, k, out var rx, out var rz);
            if (MathF.Abs(TerrainGenerator.LandHeightAt(rx, rz) - ground) > LeaningRockConfig.MaxPlainSpread) return false;
        }
        return true;
    }

    // A rock with its middle at (x, z), or null where its plan is wet, cut, uneven, too low or without room over it
    private static LeaningRock? TryRock(float x, float z, float angle, float scale, ulong hash)
    {
        var shape = new LeaningRock(x, z, angle, scale, 0, hash);
        var low = float.MaxValue;
        var high = float.MinValue;
        const int step = LeaningRockConfig.SampleStep;
        var (minX, minZ, maxX, maxZ) = shape.Box;
        for (var px = minX; px <= maxX; px += step)
        for (var pz = minZ; pz <= maxZ; pz += step)
        {
            if (!shape.IsNear(px, pz, step)) continue;
            var ground = TerrainGenerator.LandHeightAt(px, pz);
            low = MathF.Min(low, ground);
            high = MathF.Max(high, ground);
            if (high - low > LeaningRockConfig.MaxGroundSpread || !Dry(px, pz)) return null;
        }
        if (low < WorldGenerationConfig.SeaLevel + LeaningRockConfig.MinGroundAboveSea) return null;
        var rock = new LeaningRock(x, z, angle, scale, (int)MathF.Floor(low), hash);
        var ceiling = MathF.Min(WorldGenerationConfig.DynamicReliefCeilingHeight - LeaningRockConfig.CeilingClearance,
            TerrainGenerator.MountainRockHeight + LeaningRockConfig.MaxTipOverRockLine);
        return rock.Top <= ceiling ? rock : null;
    }

    // The smaller rock: to one side of the large one and a little behind, turned a little off its heading
    private static LeaningRock? Companion(LeaningRock main, float x, float z, float angle, ulong hash)
    {
        float Roll(int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));
        var scale = Roll(1, LeaningRockConfig.CompanionMinScale, LeaningRockConfig.CompanionMaxScale);
        var side = SplitMix64.Unit(hash, 2) < 0.5f ? -1f : 1f;
        var gap = Roll(3, LeaningRockConfig.CompanionMinGap, LeaningRockConfig.CompanionMaxGap);
        var across = side * (main.HalfWidth * (1f + scale) + gap);
        var along = main.Length * Roll(4, -0.6f, 0.2f);
        var cx = x + main.AxisX * along - main.AxisZ * across;
        var cz = z + main.AxisZ * along + main.AxisX * across;
        var turn = Roll(5, -LeaningRockConfig.CompanionMaxTurn, LeaningRockConfig.CompanionMaxTurn);
        if (TryRock(cx, cz, angle + turn, scale, SplitMix64.Mix(hash + 1)) is not { } rock) return null;
        var (minX, minZ, maxX, maxZ) = rock.Box;
        const float reach = LeaningRockConfig.Reach;
        return minX >= x - reach && maxX <= x + reach && minZ >= z - reach && maxZ <= z + reach ? rock : null;
    }

    // Dry open land that no ravine, canyon or crack cuts, since the rock is measured on the land height
    private static bool Dry(float x, float z) =>
        TerrainGenerator.SurfaceWaterWeight(x, z) <= 0f
        && TerrainGenerator.BiomeAt(x, z) is Biome.Steppe or Biome.Savanna or Biome.Forest
        && TerrainGenerator.CutDepthAt(x, z) == 0;

    // The whole box misses every other landform and pool; the landmarks by LandmarkGap more, so no two crowd one spot
    private static bool Clear(LeaningRockSite site)
    {
        var (minX, minZ, maxX, maxZ) = (site.MinX, site.MinZ, site.MaxX, site.MaxZ);
        var (cx, cz) = (0.5f * (minX + maxX), 0.5f * (minZ + maxZ));
        var half = 0.5f * MathF.Sqrt((float)(maxX - minX) * (maxX - minX) + (float)(maxZ - minZ) * (maxZ - minZ));
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)) return false;
        // One way only: a passage's verdict never asks for a rock
        if (Passages.MountainPassages.Meets(minX, minZ, maxX, maxZ)) return false;
        if (RangeSites.IsNear(cx, cz, half) || RockTowers.IsNear(cx, cz, half)) return false;
        if (EarthPillars.IsNear((int)cx, (int)cz, half)) return false;
        if (WaterfallSites.NearLavaRivers(cx, cz) || WaterfallSites.Meets(minX, minZ, maxX, maxZ)) return false;
        if (SpireFalls.Meets(minX, minZ, maxX, maxZ) || SeaCliffSites.Meets(minX, minZ, maxX, maxZ)) return false;
        if (WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ)) return false;
        const int gap = LeaningRockConfig.LandmarkGap;
        var (gMinX, gMinZ, gMaxX, gMaxZ) = (minX - gap, minZ - gap, maxX + gap, maxZ + gap);
        if (SpireSites.Meets(gMinX, gMinZ, gMaxX, gMaxZ) || MegaArchSites.Meets(gMinX, gMinZ, gMaxX, gMaxZ)) return false;
        if (MonolithSites.Meets(gMinX, gMinZ, gMaxX, gMaxZ) || AnomalySites.Meets(gMinX, gMinZ, gMaxX, gMaxZ)) return false;
        if (DesertRockSites.Meets(gMinX, gMinZ, gMaxX, gMaxZ)) return false;
        // One way only: the prows never ask the rocks
        if (CliffProwSites.Meets(minX, minZ, maxX, maxZ)) return false;
        if (KarstIslets.Gather(gMinX, gMinZ, gMaxX, gMaxZ, [])) return false;
        return !FunkyTerrain.Reshapes(minX, minZ, maxX, maxZ, LeaningRockConfig.FunkySampleBlocks);
    }
}
