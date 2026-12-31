using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// Where a Dynamic world's desert hollows (<see cref="DesertHollow"/>) lie: at most one per
/// <see cref="DesertHollowConfig.CellBlocks"/> cell, at the first spot tried whose disc is fairly level, dry, uncut red-sand
/// desert (<see cref="DesertZones.RedGroundAt"/>) and misses the sand sea, the volcanoes, the pyramids, the trails, the oases
/// and the hot springs. The verdict reads the land functions and those verdicts, none of which asks for a hollow or reads a
/// column it shapes. The desert's rocks, anomalies, sinkholes, oil pools and salt flats, ruins, towers, wells, boulders, mires
/// and underground rooms keep clear of the hollows in turn (<see cref="Meets"/>, <see cref="CoverTop"/>). A pure function of the cell and the seed, cached per cell.
/// </summary>
internal static class DesertHollowSites
{
    private static readonly GenerationalCache<(int X, int Z), DesertHollow?> Cache =
        new(DesertHollowConfig.CacheCapacity, DesertHollowConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), DesertHollow?> BuildFor = static cell => Build(cell.X, cell.Z);

    private static readonly int MaxReach = DesertHollow.ReachOf(DesertHollowConfig.MaxRadius);

    [ThreadStatic] private static List<DesertHollow>? t_met;

    /// <summary>Whether hollows generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => DesertHollowConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached hollow of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static DesertHollow? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every hollow whose box meets the inclusive world box; false when none does.</summary>
    internal static bool Gather(int minX, int minZ, int maxX, int maxZ, List<DesertHollow> into)
    {
        if (!Active) return false;
        var before = into.Count;
        const int cell = DesertHollowConfig.CellBlocks;
        // A hollow lies whole inside its cell
        for (var gx = FloorDiv(minX, cell); gx <= FloorDiv(maxX, cell); gx++)
        for (var gz = FloorDiv(minZ, cell); gz <= FloorDiv(maxZ, cell); gz++)
            if (SiteAt(gx, gz) is { } hollow && hollow.Meets(minX, minZ, maxX, maxZ)) into.Add(hollow);
        return into.Count > before;
    }

    /// <summary>Whether any hollow's box meets the inclusive world box.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        var met = t_met ??= [];
        met.Clear();
        return Gather(minX, minZ, maxX, maxZ, met);
    }

    /// <summary>The hollow whose changed ground holds column (x, z), or null.</summary>
    internal static DesertHollow? At(int x, int z)
    {
        if (!Active) return null;
        const int cell = DesertHollowConfig.CellBlocks;
        return SiteAt(FloorDiv(x, cell), FloorDiv(z, cell)) is { } hollow && hollow.Meets(x, z, x, z)
               && hollow.InsideRim(x, z) >= -DesertHollowConfig.ApronBlocks ? hollow : null;
    }

    /// <summary>The row an underground site near column (x, z) must keep its cover under: <paramref name="ground"/>, or the
    /// foot of a hollow's sealed rock.</summary>
    internal static int CoverTop(int x, int z, int ground)
    {
        var met = t_met ??= [];
        met.Clear();
        const int gap = DesertHollowConfig.LandmarkGap;
        if (!Gather(x - gap, z - gap, x + gap, z + gap, met)) return ground;
        foreach (var hollow in met) ground = Math.Min(ground, hollow.BandBase);
        return ground;
    }

    private static DesertHollow? Build(int gx, int gz)
    {
        var hash = SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ DesertHollowConfig.Salt);
        if (SplitMix64.Unit(hash, 0) >= DesertHollowConfig.Chance) return null;
        var widest = MathUtils.Lerp(DesertHollowConfig.MinRadius, DesertHollowConfig.MaxRadius, SplitMix64.Unit(hash, 1));
        // Red desert is patchy, so the cell is searched for it: first for a spot the rolled size fits, then for a small one
        return Find(gx, gz, widest, hash) ?? Find(gx, gz, DesertHollowConfig.MinRadius, hash);
    }

    private static DesertHollow? Find(int gx, int gz, float radius, ulong hash)
    {
        const int step = DesertHollowConfig.SpotStep;
        var reach = DesertHollow.ReachOf(radius);
        // Whole inside its cell
        var side = (DesertHollowConfig.CellBlocks - 2 * reach - 1) / step;
        var count = side * side;
        // The spots in a rolled order: a stride with no factor in common with their number visits each once
        var start = (int)(SplitMix64.Unit(hash, 2) * count);
        const int stride = 7919;
        for (var t = 0; t < count; t++)
        {
            var spot = (int)((start + (long)t * stride) % count);
            var roll = SplitMix64.Mix(hash + 7UL * (ulong)(spot + 1));
            var x = gx * DesertHollowConfig.CellBlocks + reach + (int)((spot / side + SplitMix64.Unit(roll, 0)) * step);
            var z = gz * DesertHollowConfig.CellBlocks + reach + (int)((spot % side + SplitMix64.Unit(roll, 1)) * step);
            if (IsRed(x, z) && IsClear(x, z, reach) && Fits(x, z, radius, reach, out var datum))
                return new DesertHollow(x, z, radius, datum, roll);
        }
        return null;
    }

    private static bool IsRed(int x, int z) => DesertZones.RedGroundAt(x, z)
        && TerrainGenerator.BiomeWeights(x, z, out var ocean, out _) == Biome.Desert && ocean <= 0f;

    // Level, dry, uncut red ground all over; the datum is the mean of the land round the rim
    private static bool Fits(int x, int z, float radius, int reach, out int datum)
    {
        datum = 0;
        var clear = (float)DesertHollowConfig.SpawnClearRadius + reach;
        if ((float)x * x + (float)z * z < clear * clear) return false;
        const int step = DesertHollowConfig.GroundStep;
        var (inside, pale, around, red) = (0, 0, 0, 0);
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
        {
            var square = (float)dx * dx + (float)dz * dz;
            if (square > (float)reach * reach) continue;
            var isRed = DesertZones.RedGroundAt(x + dx, z + dz);
            if (square <= radius * radius)
            {
                inside++;
                if (!isRed) pale++;
            }
            else
            {
                around++;
                if (isRed) red++;
            }
        }
        if (pale > DesertHollowConfig.MaxPaleInside * inside || red < DesertHollowConfig.MinRedAround * around) return false;

        // A cut that ends outside the rim only meets the plain
        var rim = radius * (1f + DesertHollowConfig.Lobing) + DesertHollowConfig.LandmarkGap;
        var (low, high, sum, count) = (float.MaxValue, float.MinValue, 0f, 0);
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
        {
            var square = (float)dx * dx + (float)dz * dz;
            if (square > (float)reach * reach) continue;
            float wx = x + dx, wz = z + dz;
            if (TerrainGenerator.BiomeWeights(wx, wz, out var ocean, out var desert) != Biome.Desert || ocean > 0f
                || desert < DesertHollowConfig.MinDesertWeight
                || BiomeClassifier.VolcanicProvince(wx, wz, ocean) > 0.8f * WorldGenerationConfig.VolcanicClassifyThreshold)
                return false;
            var land = TerrainGenerator.LandHeightAt(wx, wz);
            (low, high) = (MathF.Min(low, land), MathF.Max(high, land));
            if (high - low > DesertHollowConfig.MaxLandSpread
                || low < WorldGenerationConfig.SeaLevel + DesertHollowConfig.MinLandAboveSea) return false;
            if (TerrainGenerator.SurfaceWaterWeight(wx, wz) > 0f
                || square < rim * rim && TerrainGenerator.CutDepthAt(wx, wz) > 0) return false;
            sum += land;
            count++;
        }
        datum = (int)MathF.Round(sum / count);
        return true;
    }

    private static bool IsClear(int x, int z, int reach)
    {
        const int gap = DesertHollowConfig.LandmarkGap;
        var (minX, minZ, maxX, maxZ) = (x - reach - gap, z - reach - gap, x + reach + gap, z + reach + gap);
        return !FeatureExclusion.IntersectsDisc(x, z, reach + gap)
               && !(WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ))
               && !(WorldFeatureConfig.OasesEnabled && OasisGenerator.Meets(minX, minZ, maxX, maxZ));
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
