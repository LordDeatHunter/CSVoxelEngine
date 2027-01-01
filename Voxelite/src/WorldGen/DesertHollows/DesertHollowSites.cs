using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// Where a Dynamic world's desert hollows (<see cref="DesertHollow"/>) lie: at most one per
/// <see cref="DesertHollowConfig.CellBlocks"/> cell, at the first spot tried whose disc is fairly level, dry, uncut red-sand
/// desert (<see cref="DesertZones.RedGroundAt"/>) and misses the mountain ranges, the sand sea, the volcanoes, the pyramids, the trails, the oases,
/// the hot springs and the dry towers. The verdict reads the land functions and those verdicts, none of which may ask for a hollow
/// or read a column it shapes. The towers ask for nearly every other landform, so the desert's rocks, anomalies, sinkholes, oil
/// pools and salt flats keep their own verdicts and are left out only where they are written. Ruins, battle towers, wells,
/// boulders, mires and underground rooms keep clear of the hollows in turn (<see cref="Meets"/>, <see cref="CoverTop"/>). A pure
/// function of the cell and the seed, cached per cell.
/// </summary>
internal static class DesertHollowSites
{
    private static readonly GenerationalCache<(int X, int Z), DesertHollow?> Cache =
        new(DesertHollowConfig.CacheCapacity, DesertHollowConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), DesertHollow?> BuildFor = static cell => Build(cell.X, cell.Z);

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
               && hollow.Holds(x, z) ? hollow : null;
    }

    /// <summary>The hollow of the cell column (x, z) lies in, which is the one that shaped it if any did.</summary>
    internal static DesertHollow? Near(int x, int z) =>
        SiteAt(FloorDiv(x, DesertHollowConfig.CellBlocks), FloorDiv(z, DesertHollowConfig.CellBlocks));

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
        // Red desert is patchy, so the cell is searched for it: first for a spot the rolled size fits, then for a small one. A
        // range needs more room, and where a cell has none its hollow keeps a level rim
        var spots = RedSpots(gx, gz, hash);
        if (spots.Count == 0) return null;
        var size = SplitMix64.Unit(hash, 1);
        return (SplitMix64.Unit(hash, 3) < DesertHollowConfig.RangeChance
                   ? Find(gx, gz, spots, DesertHollowConfig.MinRangeRadius, DesertHollowConfig.MaxRangeRadius, size, true)
                   : null)
               ?? Find(gx, gz, spots, DesertHollowConfig.MinRadius, DesertHollowConfig.MaxRadius, size, false);
    }

    // The cell's spots on red ground, a jittered grid of them in a rolled order, each with its hash
    private static List<(int X, int Z, ulong Hash)> RedSpots(int gx, int gz, ulong hash)
    {
        const int side = DesertHollowConfig.CellBlocks / DesertHollowConfig.SpotStep;
        const int count = side * side;
        var spots = new List<(int X, int Z, ulong Hash)>();
        // A stride with no factor in common with the number of spots visits each once
        var start = (int)(SplitMix64.Unit(hash, 2) * count);
        const int stride = 7919;
        for (var t = 0; t < count; t++)
        {
            var spot = (int)((start + (long)t * stride) % count);
            var roll = SplitMix64.Mix(hash + 7UL * (ulong)(spot + 1));
            var x = gx * DesertHollowConfig.CellBlocks + (int)((spot / side + SplitMix64.Unit(roll, 0)) * DesertHollowConfig.SpotStep);
            var z = gz * DesertHollowConfig.CellBlocks + (int)((spot % side + SplitMix64.Unit(roll, 1)) * DesertHollowConfig.SpotStep);
            if (IsRed(x, z)) spots.Add((x, z, roll));
        }
        return spots;
    }

    private static DesertHollow? Find(int gx, int gz, List<(int X, int Z, ulong Hash)> spots, float smallest, float widest,
        float size, bool isRaised)
    {
        var width = isRaised ? HollowRange.MaxWidth : DesertHollowConfig.ApronBlocks;
        for (var pass = 0; pass < 2; pass++)
        {
            var radius = pass == 0 ? MathUtils.Lerp(smallest, widest, size) : smallest;
            foreach (var (x, z, hash) in spots)
            {
                var rim = new HollowRim(hash, radius);
                var reach = (int)(rim.Farthest + width) + 2;
                // Whole inside its cell
                if (FloorDiv(x - reach, DesertHollowConfig.CellBlocks) != gx || FloorDiv(x + reach, DesertHollowConfig.CellBlocks) != gx
                    || FloorDiv(z - reach, DesertHollowConfig.CellBlocks) != gz || FloorDiv(z + reach, DesertHollowConfig.CellBlocks) != gz)
                    continue;
                if (IsRedEnough(x, z, rim) && Fits(x, z, rim, width, out var datum) && IsClear(x, z, rim, width, reach))
                    return new DesertHollow(x, z, rim, radius, datum, hash, isRaised);
            }
        }
        return null;
    }

    private static bool IsRed(int x, int z) => DesertZones.RedGroundAt(x, z)
        && TerrainGenerator.BiomeWeights(x, z, out var ocean, out _) == Biome.Desert && ocean <= 0f;

    // Whether nearly all of the basin and enough of its apron lie in red ground
    private static bool IsRedEnough(int x, int z, in HollowRim rim)
    {
        const int step = DesertHollowConfig.GroundStep;
        var reach = (int)(rim.Farthest + DesertHollowConfig.ApronBlocks);
        var (basin, pale, around, red) = (0, 0, 0, 0);
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
        {
            var inside = rim.Inside(dx, dz);
            if (inside < -DesertHollowConfig.ApronBlocks) continue;
            var isRed = DesertZones.RedGroundAt(x + dx, z + dz);
            if (inside >= 0f)
            {
                basin++;
                if (!isRed) pale++;
            }
            else
            {
                around++;
                if (isRed) red++;
            }
        }
        return pale <= DesertHollowConfig.MaxPaleInside * basin && red >= DesertHollowConfig.MinRedAround * around;
    }

    // Fairly level, dry, uncut desert under the basin and its apron, and dry land out to a range's foot; the datum is the mean of
    // the land the basin and its apron take up
    private static bool Fits(int x, int z, in HollowRim rim, float width, out int datum)
    {
        datum = 0;
        var reach = (int)(rim.Farthest + width);
        var clear = (float)DesertHollowConfig.SpawnClearRadius + reach;
        if ((float)x * x + (float)z * z < clear * clear) return false;
        const int step = DesertHollowConfig.GroundStep;
        var (near, far, sum, count) = (new LandSpan(), new LandSpan(), 0f, 0);
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
        {
            var inside = rim.Inside(dx, dz);
            if (inside < -width) continue;
            float wx = x + dx, wz = z + dz;
            var biome = TerrainGenerator.BiomeWeights(wx, wz, out var ocean, out var desert);
            if (ocean > 0f || inside > -DesertHollowConfig.ApronBlocks
                && (biome != Biome.Desert || desert < DesertHollowConfig.MinDesertWeight)
                || BiomeClassifier.VolcanicProvince(wx, wz, ocean) > 0.8f * WorldGenerationConfig.VolcanicClassifyThreshold)
                return false;
            var land = TerrainGenerator.LandHeightAt(wx, wz);
            if (land < WorldGenerationConfig.SeaLevel + (inside < -DesertHollowConfig.ApronBlocks ? 1f : DesertHollowConfig.MinLandAboveSea)
                || far.Add(land) > DesertHollowConfig.MaxRangeLandSpread
                || TerrainGenerator.SurfaceWaterWeight(wx, wz) > 0f) return false;
            // A cut that ends outside the rim only meets the plain
            if (inside > -DesertHollowConfig.LandmarkGap && TerrainGenerator.CutDepthAt(wx, wz) > 0) return false;
            if (inside < -DesertHollowConfig.ApronBlocks) continue;
            if (near.Add(land) > DesertHollowConfig.MaxLandSpread) return false;
            sum += land;
            count++;
        }
        datum = (int)MathF.Round(sum / count);
        return far.High <= datum + DesertHollowConfig.MaxLandOverDatum;
    }

    // The lowest and highest land seen so far
    private struct LandSpan()
    {
        private float _low = float.MaxValue, _high = float.MinValue;

        internal float High => _high;

        internal float Add(float land)
        {
            (_low, _high) = (MathF.Min(_low, land), MathF.Max(_high, land));
            return _high - _low;
        }
    }

    private static bool IsClear(int x, int z, in HollowRim rim, float width, int reach)
    {
        const int gap = DesertHollowConfig.LandmarkGap;
        var (minX, minZ, maxX, maxZ) = (x - reach - gap, z - reach - gap, x + reach + gap, z + reach + gap);
        return !RangeSites.IsNear(x, z, reach + gap) && !FeatureExclusion.IntersectsDisc(x, z, reach + gap)
               && !(WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ))
               && !(WorldFeatureConfig.OasesEnabled && OasisGenerator.Meets(minX, minZ, maxX, maxZ))
               // Last, since a tower group's verdict asks for every landform round it
               && !MeetsTowers(x, z, rim, width, reach);
    }

    // Whether the towers' slopes and the boulders past them come near the hollow's own outline. A row of towers fills little of
    // its box, so the boxes only say where to look
    private static bool MeetsTowers(int x, int z, in HollowRim rim, float width, int reach)
    {
        const int gap = DesertHollowConfig.TowerGap;
        if (!DryTowerSites.Meets(x - reach - gap, z - reach - gap, x + reach + gap, z + reach + gap)) return false;
        for (var dx = -reach; dx <= reach; dx += DesertHollowConfig.TowerStep)
        for (var dz = -reach; dz <= reach; dz += DesertHollowConfig.TowerStep)
            if (rim.Inside(dx, dz) >= -width && DryTowerSites.IsNear(x + dx, z + dz, gap)) return true;
        return false;
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
