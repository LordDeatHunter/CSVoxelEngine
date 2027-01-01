using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.DesertRocks;

/// <summary>
/// Where a Dynamic world's desert rock formations stand. One candidate per <see cref="DesertRockConfig.CellBlocks"/>
/// cell, rolled with <see cref="DesertRockConfig.Chance"/> and kept <see cref="DesertRockConfig.CellMargin"/> off the
/// cell's edges, its center deep in the desert (<see cref="DesertRockConfig.MinDesertWeight"/>), off the spawn clearing,
/// the volcanic province and the lava rivers. The hash picks the kind (<see cref="KindFor"/>), whose builder
/// (<see cref="DesertRockForms"/>) is tried at the center and at a few more spots of the cell; the first form that fits
/// is kept if its whole box misses the erg and the volcano guards (<see cref="FeatureExclusion"/>), every worldgen
/// anomaly by <see cref="DesertRockConfig.AnomalyGap"/>, every waterfall and hot spring, every oasis by
/// <see cref="DesertRockConfig.OasisGap"/> and every desert sinkhole. Ruins and towers keep clear of the sites in turn
/// (<see cref="Meets"/>).
/// <para>
/// The verdict reads only the column functions and those features' verdicts, none of which reads a column this pass
/// shapes (they measure the <see cref="WaterfallProbe"/> columns, computed without desert rocks), so the column pass
/// (<see cref="DesertRockColumns"/>) and the structures can both ask. A pure function of the cell and the seed, cached
/// per cell.
/// </para>
/// </summary>
internal static class DesertRockSites
{
    private const int Salt = 0x44524F4B; // "DROK"

    private static readonly GenerationalCache<(int X, int Z), DesertRockSite?> Cache =
        new(DesertRockConfig.CacheCapacity, DesertRockConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), DesertRockSite?> BuildFor = Build;

    /// <summary>Whether desert rocks generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => DesertRockConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached site of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static DesertRockSite? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every site whose box meets the inclusive world box; false when none does. For the
    /// passes that write one: a rock a desert hollow swallows is left out here, and only here, since the hollows ask landforms
    /// that ask <see cref="Meets"/>.</summary>
    internal static bool SitesMeeting(int minX, int minZ, int maxX, int maxZ, List<DesertRockSite> into)
    {
        if (!Active) return false;
        var found = false;
        const int cell = DesertRockConfig.CellBlocks;
        var reach = DesertRockForms.Reach;
        for (var gx = FloorDiv(minX - reach, cell); gx <= FloorDiv(maxX + reach, cell); gx++)
        for (var gz = FloorDiv(minZ - reach, cell); gz <= FloorDiv(maxZ + reach, cell); gz++)
        {
            if (SiteAt(gx, gz) is not { } site || !site.Meets(minX, minZ, maxX, maxZ) || InHollow(site)) continue;
            into.Add(site);
            found = true;
        }
        return found;
    }

    /// <summary>Whether any site's box meets the inclusive world box (a ruin or a tower keeps clear of them).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        const int cell = DesertRockConfig.CellBlocks;
        var reach = DesertRockForms.Reach;
        for (var gx = FloorDiv(minX - reach, cell); gx <= FloorDiv(maxX + reach, cell); gx++)
        for (var gz = FloorDiv(minZ - reach, cell); gz <= FloorDiv(maxZ + reach, cell); gz++)
            if (SiteAt(gx, gz)?.Meets(minX, minZ, maxX, maxZ) == true) return true;
        return false;
    }

    /// <summary>Whether a desert hollow swallows the site, so nothing of it is written. No site's verdict may ask it.</summary>
    internal static bool InHollow(DesertRockSite site) =>
        DesertHollowSites.Meets(site.Box.MinX, site.Box.MinZ, site.Box.MaxX, site.Box.MaxZ);

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static DesertRockSite? Build((int X, int Z) cell)
    {
        const int size = DesertRockConfig.CellBlocks;
        const int margin = DesertRockConfig.CellMargin;
        const int span = size - 2 * margin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= DesertRockConfig.Chance) return null;
        var kind = KindFor(SplitMix64.Unit(hash, 3));
        for (var t = 0; t < DesertRockConfig.SpotTries; t++)
        {
            var formHash = SplitMix64.Mix(hash ^ (0xA5A5A5A5UL + (ulong)t));
            var cx = cell.X * size + margin + SplitMix64.Unit(formHash, 1) * span;
            var cz = cell.Z * size + margin + SplitMix64.Unit(formHash, 2) * span;
            if (!Deserted(cx, cz)) continue;
            var site = kind switch
            {
                DesertRockKind.Butte => DesertRockForms.Butte(cx, cz, formHash),
                DesertRockKind.SlenderArch => DesertRockForms.SlenderArch(cx, cz, formHash),
                DesertRockKind.GreatArch => DesertRockForms.GreatArch(cx, cz, formHash),
                DesertRockKind.WaveRock => DesertRockForms.WaveRock(cx, cz, formHash),
                _ => DesertRockForms.CaveRock(cx, cz, formHash),
            };
            if (site is not null && Clear(site)) return site;
        }
        return null;
    }

    /// <summary>The kind a roll (0..1) draws, by the kinds' weights.</summary>
    internal static DesertRockKind KindFor(float roll)
    {
        ReadOnlySpan<float> weights =
        [
            DesertRockConfig.ButteWeight, DesertRockConfig.SlenderArchWeight, DesertRockConfig.GreatArchWeight,
            DesertRockConfig.WaveRockWeight, DesertRockConfig.CaveRockWeight,
        ];
        var total = 0f;
        foreach (var weight in weights) total += weight;
        var pick = roll * total;
        for (var k = 0; k < weights.Length; k++)
        {
            if (pick < weights[k]) return (DesertRockKind)k;
            pick -= weights[k];
        }
        return (DesertRockKind)(weights.Length - 1);
    }

    // A center deep in the desert, off the spawn clearing, the volcanic province and the lava rivers
    private static bool Deserted(float x, float z)
    {
        var clear = DesertRockConfig.SpawnClearRadius + DesertRockForms.Reach;
        if (x * x + z * z < (float)clear * clear) return false;
        if (TerrainGenerator.BiomeWeights(x, z, out var ocean, out var desert) != Biome.Desert
            || ocean > 0f || desert < DesertRockConfig.MinDesertWeight)
            return false;
        return BiomeClassifier.VolcanicProvince(x, z, ocean) <= WorldGenerationConfig.VolcanicClassifyThreshold * 0.8f
               && !WaterfallSites.NearLavaRivers(x, z);
    }

    // The whole box misses the spawn clearing, the erg and the volcano guards, the anomalies, the water features, the
    // oases, the salt flats and the desert sinkholes
    private static bool Clear(DesertRockSite site)
    {
        var (minX, minZ, maxX, maxZ) = site.Box;
        long nearX = Math.Clamp(0, minX, maxX);
        long nearZ = Math.Clamp(0, minZ, maxZ);
        if (nearX * nearX + nearZ * nearZ < (long)DesertRockConfig.SpawnClearRadius * DesertRockConfig.SpawnClearRadius)
            return false;
        const int gap = DesertRockConfig.AnomalyGap;
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)
            || AnomalySites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
            || WaterfallSites.Meets(minX, minZ, maxX, maxZ))
            return false;
        if (WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ)) return false;
        if (SaltFlats.Meets(minX, minZ, maxX, maxZ)) return false;
        var halfX = (maxX - minX) / 2;
        var halfZ = (maxZ - minZ) / 2;
        var radius = (int)MathF.Ceiling(MathF.Sqrt(halfX * halfX + halfZ * halfZ)) + DesertRockConfig.OasisGap;
        if (WorldFeatureConfig.OasesEnabled && OasisGenerator.IntersectsCandidateDisc(minX + halfX, minZ + halfZ, radius))
            return false;
        for (var x = minX; x <= maxX + 7; x += 8)
        for (var z = minZ; z <= maxZ + 7; z += 8)
            if (DesertSinkholes.IsNear(Math.Min(x, maxX), Math.Min(z, maxZ))) return false;
        return true;
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
