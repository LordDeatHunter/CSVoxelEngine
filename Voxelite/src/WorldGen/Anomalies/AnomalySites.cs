using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// Where a Dynamic world's anomalies stand. One candidate per <see cref="AnomalyConfig.CellBlocks"/> cell, rolled with
/// <see cref="AnomalyConfig.Chance"/> and kept <see cref="AnomalyConfig.CellMargin"/> off the cell's edges; the land at
/// its center picks the kind (<see cref="KindFor"/>): a coast (the shallow sea or land near it) floating islands, sea
/// needles and overhangs; mountain land needles, overhangs and slots; then each biome its own mix (the forest floating
/// islands and hollow hills, the taiga needles and slots, the steppe and savanna pillars and mushroom rocks, the desert
/// bare-rock mushrooms, needles and slots, the jungle islands and sinkholes). The Charred province (the scorchlands have
/// their own), the wetlands, the spawn clearing, the volcanoes' guards and the erg stay clear, and a site's whole box
/// misses every waterfall (a raised river's too), hot spring, oasis, spire, mega arch and sea cliff and the funky terrain (its forms are measured on the plain
/// land height); every spot a form stands on is dry and uncut by a ravine or canyon. Ruins and towers keep clear of the
/// sites in turn (<see cref="Meets"/>).
/// <para>
/// The verdict reads only the column functions (<see cref="TerrainGenerator.LandHeightAt"/>, the biome and water
/// weights) and those other features' verdicts, none of which reads a column this pass shapes (they measure the
/// <see cref="WaterfallProbe"/> columns, computed without anomalies), so the column pass (<see cref="AnomalyColumns"/>)
/// and the structures can both ask. A pure function of the cell and the seed, cached per cell.
/// </para>
/// </summary>
internal static class AnomalySites
{
    private const int Salt = 0x414E4F4D; // "ANOM"

    private static readonly GenerationalCache<(int X, int Z), AnomalySite?> Cache =
        new(AnomalyConfig.CacheCapacity, AnomalyConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), AnomalySite?> BuildFor = Build;

    /// <summary>Whether anomalies generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => AnomalyConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached site of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static AnomalySite? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every site whose box meets the inclusive world box; false when none does. For the
    /// passes that write one: a anomaly a desert hollow swallows is left out here, and only here, since the hollows ask landforms
    /// that ask <see cref="Meets"/>.</summary>
    internal static bool SitesMeeting(int minX, int minZ, int maxX, int maxZ, List<AnomalySite> into)
    {
        if (!Active) return false;
        var found = false;
        const int cell = AnomalyConfig.CellBlocks;
        var reach = AnomalyForms.Reach;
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
        const int cell = AnomalyConfig.CellBlocks;
        var reach = AnomalyForms.Reach;
        for (var gx = FloorDiv(minX - reach, cell); gx <= FloorDiv(maxX + reach, cell); gx++)
        for (var gz = FloorDiv(minZ - reach, cell); gz <= FloorDiv(maxZ + reach, cell); gz++)
            if (SiteAt(gx, gz)?.Meets(minX, minZ, maxX, maxZ) == true) return true;
        return false;
    }

    /// <summary>Whether a desert hollow swallows the site, so nothing of it is written. No site's verdict may ask it.</summary>
    internal static bool InHollow(AnomalySite site) =>
        DesertHollowSites.Meets(site.Box.MinX, site.Box.MinZ, site.Box.MaxX, site.Box.MaxZ);

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static AnomalySite? Build((int X, int Z) cell)
    {
        const int size = AnomalyConfig.CellBlocks;
        const int margin = AnomalyConfig.CellMargin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= AnomalyConfig.Chance) return null;
        const int span = size - 2 * margin;
        var cx = cell.X * size + margin + SplitMix64.Unit(hash, 1) * span;
        var cz = cell.Z * size + margin + SplitMix64.Unit(hash, 2) * span;

        if (Land(cx, cz) is not { } land) return null;
        var kind = KindFor(land.Biome, land.Coast, land.Mountain, SplitMix64.Unit(hash, 3));
        if (kind is not { } k) return null;

        // The kind's form at the center, or at the first of a few more spots of the cell on the same land whose ground
        // holds it (a ledge needs a slope, a slot a hill, a hollow hill level ground)
        for (var t = 0; t < AnomalyConfig.SpotTries; t++)
        {
            var formHash = SplitMix64.Mix(hash ^ (0xA5A5A5A5UL + (ulong)t));
            if (t > 0)
            {
                cx = cell.X * size + margin + SplitMix64.Unit(formHash, 1) * span;
                cz = cell.Z * size + margin + SplitMix64.Unit(formHash, 2) * span;
                if (Land(cx, cz) != land) continue;
            }
            var site = Form(k, cx, cz, formHash, land.Coast, land.Bare);
            if (site is not null && Clear(site)) return site;
        }
        return null;
    }

    /// <summary>The land at a spot as the kind tables read it, or null where no anomaly stands (the spawn clearing, the
    /// Charred province and its fringe, the wetlands, the wide beaches, the lava rivers, the deep sea).</summary>
    private static LandClass? Land(float x, float z)
    {
        var clear = AnomalyConfig.SpawnClearRadius + AnomalyForms.Reach;
        if (x * x + z * z < (float)clear * clear) return null;
        var biome = TerrainGenerator.BiomeWeights(x, z, out var ocean, out _);
        if (biome is Biome.Charred or Biome.Swamp or Biome.Mangrove or Biome.Beach) return null;
        if (BiomeClassifier.VolcanicProvince(x, z, ocean) > WorldGenerationConfig.VolcanicClassifyThreshold * 0.8f)
            return null;
        if (WaterfallSites.NearLavaRivers(x, z)) return null;
        var ground = TerrainGenerator.LandHeightAt(x, z);
        // The desert keeps its own kinds wherever it reaches, all of them bare rock (its sand would hang in the air)
        var bare = biome == Biome.Desert;
        var coast = !bare && (biome == Biome.Ocean || ocean > AnomalyConfig.CoastOceanWeight);
        if (coast && ground < WorldGenerationConfig.SeaLevel - AnomalyConfig.CoastMaxDepth) return null;
        var mountain = !bare && !coast && ground >= TerrainGenerator.MountainRockHeight;
        return new LandClass(biome, coast, mountain, bare);
    }

    private readonly record struct LandClass(Biome Biome, bool Coast, bool Mountain, bool Bare);

    private static AnomalySite? Form(AnomalyKind kind, float cx, float cz, ulong hash, bool coast, bool bare) => kind switch
    {
        AnomalyKind.FloatingIsland => AnomalyForms.FloatingIsland(cx, cz, hash, coast, bare),
        AnomalyKind.Overhang => AnomalyForms.Overhang(cx, cz, hash),
        AnomalyKind.Pillars => AnomalyForms.Pillars(cx, cz, hash),
        AnomalyKind.Needle => AnomalyForms.Needle(cx, cz, hash, coast),
        AnomalyKind.Sinkhole => AnomalyForms.Sinkhole(cx, cz, hash, bare),
        AnomalyKind.SlotCanyon => AnomalyForms.SlotCanyon(cx, cz, hash, bare),
        AnomalyKind.MushroomRock => AnomalyForms.MushroomRock(cx, cz, hash, bare),
        _ => AnomalyForms.HollowHill(cx, cz, hash),
    };

    // The kinds each kind of land draws from, with their weights
    private static readonly (AnomalyKind Kind, float Weight)[] CoastKinds =
        [(AnomalyKind.FloatingIsland, 3f), (AnomalyKind.Needle, 1.5f), (AnomalyKind.Overhang, 2f)];
    private static readonly (AnomalyKind Kind, float Weight)[] MountainKinds =
        [(AnomalyKind.Needle, 3f), (AnomalyKind.Overhang, 3f), (AnomalyKind.SlotCanyon, 1.5f), (AnomalyKind.FloatingIsland, 1f)];
    private static readonly (AnomalyKind Kind, float Weight)[] ForestKinds =
    [
        (AnomalyKind.FloatingIsland, 3f), (AnomalyKind.HollowHill, 3f), (AnomalyKind.Overhang, 2f),
        (AnomalyKind.Sinkhole, 2f), (AnomalyKind.Pillars, 1f), (AnomalyKind.SlotCanyon, 1f), (AnomalyKind.MushroomRock, 1f),
    ];
    private static readonly (AnomalyKind Kind, float Weight)[] TaigaKinds =
    [
        (AnomalyKind.Needle, 2f), (AnomalyKind.SlotCanyon, 2f), (AnomalyKind.Overhang, 2f), (AnomalyKind.Sinkhole, 2f),
        (AnomalyKind.FloatingIsland, 1f), (AnomalyKind.HollowHill, 1.5f),
    ];
    private static readonly (AnomalyKind Kind, float Weight)[] SteppeKinds =
    [
        (AnomalyKind.Pillars, 3f), (AnomalyKind.MushroomRock, 2f), (AnomalyKind.SlotCanyon, 2f), (AnomalyKind.HollowHill, 2f),
        (AnomalyKind.Sinkhole, 1f), (AnomalyKind.FloatingIsland, 1f),
    ];
    private static readonly (AnomalyKind Kind, float Weight)[] SavannaKinds =
    [
        (AnomalyKind.MushroomRock, 3f), (AnomalyKind.Pillars, 2f), (AnomalyKind.FloatingIsland, 1f),
        (AnomalyKind.Sinkhole, 1f), (AnomalyKind.SlotCanyon, 1f),
    ];
    private static readonly (AnomalyKind Kind, float Weight)[] DesertKinds =
        [(AnomalyKind.MushroomRock, 3f), (AnomalyKind.SlotCanyon, 3f), (AnomalyKind.Needle, 1.5f), (AnomalyKind.Sinkhole, 2f)];
    private static readonly (AnomalyKind Kind, float Weight)[] JungleKinds =
    [
        (AnomalyKind.FloatingIsland, 3f), (AnomalyKind.Sinkhole, 3f), (AnomalyKind.Pillars, 2f), (AnomalyKind.Overhang, 1f),
        (AnomalyKind.HollowHill, 1f),
    ];

    /// <summary>The kind the land at a center draws with <paramref name="roll"/> (0..1), or null for land without any.</summary>
    internal static AnomalyKind? KindFor(Biome biome, bool coast, bool mountain, float roll)
    {
        var table = coast ? CoastKinds
            : mountain ? MountainKinds
            : biome switch
            {
                Biome.Forest => ForestKinds,
                Biome.Taiga or Biome.Frozen => TaigaKinds,
                Biome.Steppe => SteppeKinds,
                Biome.Savanna => SavannaKinds,
                Biome.Desert => DesertKinds,
                Biome.Jungle => JungleKinds,
                _ => null,
            };
        if (table is null) return null;
        var total = 0f;
        foreach (var (_, weight) in table) total += weight;
        var pick = roll * total;
        foreach (var (kind, weight) in table)
        {
            if (pick < weight) return kind;
            pick -= weight;
        }
        return table[^1].Kind;
    }

    // The whole box misses the spawn clearing, the volcano guards and the erg, and every other big landform; the
    // spire clusters, mega arches and rock monoliths by LandmarkGap more, so two kinds of landmark never crowd one spot
    private static bool Clear(AnomalySite site)
    {
        var (minX, minZ, maxX, maxZ) = site.Box;
        var nearX = Math.Clamp(0, minX, maxX);
        var nearZ = Math.Clamp(0, minZ, maxZ);
        if ((long)nearX * nearX + (long)nearZ * nearZ < (long)AnomalyConfig.SpawnClearRadius * AnomalyConfig.SpawnClearRadius)
            return false;
        const int gap = AnomalyConfig.LandmarkGap;
        // The box's half diagonal reaches every corner, so a range is kept off the whole of it
        var half = 0.5f * MathF.Sqrt((float)(maxX - minX) * (maxX - minX) + (float)(maxZ - minZ) * (maxZ - minZ));
        return !FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)
               && !RangeSites.IsRangeNear(0.5f * (minX + maxX), 0.5f * (minZ + maxZ), half)
               && !SpireSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
               && !SpireFalls.Meets(minX, minZ, maxX, maxZ)
               && !MegaArchSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
               && !MonolithSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)
               && !SeaCliffSites.Meets(minX, minZ, maxX, maxZ)
               && !WaterfallSites.Meets(minX, minZ, maxX, maxZ)
               && !SmallWaterMeets(minX, minZ, maxX, maxZ)
               && !FunkyTerrain.Reshapes(minX, minZ, maxX, maxZ, AnomalyConfig.FunkySampleBlocks);
    }

    /// <summary>Whether a hot spring or an oasis pond stands in the box (shared with the monoliths).</summary>
    // Each digs its own pool and holds its own water there, which
    // the anomaly's cut and forms would split or bury (the oasis test is its raw roll, a little wider than the pond)
    internal static bool SmallWaterMeets(int minX, int minZ, int maxX, int maxZ)
    {
        var halfX = (maxX - minX) / 2;
        var halfZ = (maxZ - minZ) / 2;
        var radius = (int)MathF.Ceiling(MathF.Sqrt(halfX * halfX + halfZ * halfZ));
        return (WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ))
               || (WorldFeatureConfig.OasesEnabled && OasisGenerator.IntersectsCandidateDisc(minX + halfX, minZ + halfZ, radius));
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
