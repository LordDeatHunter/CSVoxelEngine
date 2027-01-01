using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Ocean;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Monoliths;

/// <summary>
/// Where a Dynamic world's rock monoliths (<see cref="Monolith"/>) stand. One candidate per
/// <see cref="MonolithConfig.CellBlocks"/> cell, rolled with <see cref="MonolithConfig.Chance"/> and kept
/// <see cref="MonolithConfig.CellMargin"/> off the cell's edges, is tried at its spot and then at up to
/// <see cref="MonolithConfig.SpotTries"/> - 1 more spots of the cell. A spot holds a group when it lies in forest,
/// steppe, savanna, jungle or taiga below the snow and rock lines, off an extreme range's bare body and a wild massif,
/// away from the Charred province and the lava rivers, and out of the spawn clearing. The main monolith (a tower, a fin
/// or a dome) stands there and up to two lesser ones beside it, each on dry, unravined, level-enough land over the sea
/// and under the terrain ceiling and the altitude's snow. The group's box misses the volcano guards and the erg, every spire cluster and mega
/// arch by <see cref="MonolithConfig.LandmarkGap"/> more, every spire fall, sea cliff, waterfall, hot spring and oasis,
/// the funky terrain and the sea (<see cref="SeaReach"/>). The worldgen anomalies, ruins and battle towers keep clear of
/// the groups in turn (<see cref="Meets"/>).
/// <para>
/// The verdict reads only the column functions and those other features' verdicts, none of which reads a column this
/// feature shapes (they measure the <see cref="WaterfallProbe"/> columns, computed without monoliths), so the column
/// pass (<see cref="MonolithColumns"/>), the anomalies and the structures can all ask. A pure function of the cell and
/// the seed, cached per cell.
/// </para>
/// </summary>
internal static class MonolithSites
{
    private const int Salt = 0x4D4F4E4F; // "MONO"

    /// <summary>The farthest any cell of a group lies from its center: the main monolith's widest outline with its
    /// bulge, ribs and skirt, a lesser one beyond it, and the boulders past that.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(
        (MaxOutline(1f) + MonolithConfig.MaxLean) * (1f + MonolithConfig.MaxBulge)
        + MonolithConfig.SatelliteMaxGap + 2f * MaxOutline(MonolithConfig.SatelliteMaxScale)
        + MonolithConfig.SkirtMaxWidth * 1.4f + MonolithConfig.BoulderReach + MonolithConfig.BoulderMaxRadius
        + MonolithConfig.RibDepth + MonolithConfig.BedJitter) + 4;

    private static readonly GenerationalCache<(int X, int Z), MonolithGroup?> Cache =
        new(MonolithConfig.CacheCapacity, MonolithConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), MonolithGroup?> BuildFor = Build;

    private static readonly Func<float, float, float> GroundAt = TerrainGenerator.LandHeightAt;

    /// <summary>Whether monoliths generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => MonolithConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached group of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static MonolithGroup? GroupAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every group whose box meets the inclusive world box; false when none does.</summary>
    internal static bool GroupsMeeting(int minX, int minZ, int maxX, int maxZ, List<MonolithGroup> into)
    {
        if (!Active) return false;
        var found = false;
        const int cell = MonolithConfig.CellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
        {
            if (GroupAt(gx, gz) is not { } group || !group.Meets(minX, minZ, maxX, maxZ)) continue;
            into.Add(group);
            found = true;
        }
        return found;
    }

    /// <summary>Whether any group's box meets the inclusive world box (an anomaly, a ruin or a tower keeps clear of them).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        const int cell = MonolithConfig.CellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
            if (GroupAt(gx, gz)?.Meets(minX, minZ, maxX, maxZ) == true) return true;
        return false;
    }

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static MonolithGroup? Build((int X, int Z) cell)
    {
        const int size = MonolithConfig.CellBlocks;
        const int margin = MonolithConfig.CellMargin;
        const int span = size - 2 * margin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= MonolithConfig.Chance) return null;

        for (var t = 0; t < MonolithConfig.SpotTries; t++)
        {
            var spotHash = t == 0 ? hash : SplitMix64.Mix(hash ^ (0x5A5A5A5AUL + (ulong)t));
            var cx = cell.X * size + margin + SplitMix64.Unit(spotHash, 1) * span;
            var cz = cell.Z * size + margin + SplitMix64.Unit(spotHash, 2) * span;
            if (!HoldsGroup(cx, cz)) continue;
            var group = Group(cx, cz, SplitMix64.Mix(spotHash + 0x4D4F4E4FUL));
            if (group is not null && Clear(group)) return group;
        }
        return null;
    }

    internal enum Kind { Tower, Fin, Dome }

    // The spot's gates: land a group may stand in at all
    private static bool HoldsGroup(float cx, float cz)
    {
        var clear = MonolithConfig.SpawnClearRadius + Reach;
        if (cx * cx + cz * cz < (float)clear * clear) return false;
        var biome = TerrainGenerator.BiomeWeights(cx, cz, out var ocean, out _);
        if (biome is not (Biome.Forest or Biome.Steppe or Biome.Savanna or Biome.Jungle or Biome.Taiga)) return false;
        if (TerrainGenerator.ColdWeight(cx, cz) >= WorldGenerationConfig.SnowColdThreshold) return false;
        if (TerrainGenerator.LandHeightAt(cx, cz) >= TerrainGenerator.MountainRockHeight) return false;
        if (BiomeClassifier.VolcanicProvince(cx, cz, ocean) > WorldGenerationConfig.VolcanicClassifyThreshold * 0.8f)
            return false;
        if (ExtremeRanges.FunkShare(cx, cz) < 0.5f) return false;
        if (WaterfallSites.NearLavaRivers(cx, cz)) return false;
        if (FeatureExclusion.IntersectsDisc((int)cx, (int)cz, Reach)) return false;
        if (VolcanoSites.IntersectsConeDisc(cx, cz, Reach)) return false;
        return !RangeSites.IsNear(cx, cz, Reach);
    }

    // The main monolith at the spot and up to two lesser ones beside it; null when the main one does not fit
    private static MonolithGroup? Group(float cx, float cz, ulong hash)
    {
        var roll = SplitMix64.Unit(hash, 0);
        var kind = roll < MonolithConfig.TowerShare ? Kind.Tower
            : roll < MonolithConfig.TowerShare + MonolithConfig.FinShare ? Kind.Fin : Kind.Dome;
        if (TryForm(kind, cx, cz, 1f, SplitMix64.Mix(hash + 1), out var mainHeight) is not { } first) return null;
        var forms = new List<Monolith>(3) { first };

        var count = 1 + (SplitMix64.Unit(hash, 1) < MonolithConfig.SecondChance ? 1 : 0)
                      + (SplitMix64.Unit(hash, 2) < MonolithConfig.ThirdChance ? 1 : 0);
        var angle0 = SplitMix64.Unit(hash, 3) * MathF.Tau;
        for (var k = 1; k < count; k++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            var angle = angle0 + (k - 1) * MathF.PI * MathUtils.Lerp(0.6f, 1.3f, SplitMix64.Unit(h, 0));
            var (s, c) = MathF.SinCos(angle);
            var scale = MathUtils.Lerp(MonolithConfig.SatelliteMinScale, MonolithConfig.SatelliteMaxScale,
                SplitMix64.Unit(h, 1));
            var satKind = (Kind)(int)(SplitMix64.Unit(h, 2) * 3f);
            // Its own half-width toward the main one, guessed from its rolled radius before it is built
            var gap = MathUtils.Lerp(MonolithConfig.SatelliteMinGap, MonolithConfig.SatelliteMaxGap, SplitMix64.Unit(h, 3));
            var own = RadiusOf(satKind, scale, SplitMix64.Unit(SplitMix64.Mix(h + 1), 10)) * 1.15f;
            var d = first.OutlineRadius(c, s) * (1f + first.Bulge) + gap + own;
            if (TryForm(satKind, cx + c * d, cz + s * d, scale, SplitMix64.Mix(h + 1), out _, mainHeight) is { } satellite)
                forms.Add(satellite);
        }
        return new MonolithGroup(cx, cz, forms.ToArray());
    }

    private static float RadiusOf(Kind kind, float scale, float u) => scale * kind switch
    {
        Kind.Tower => MathUtils.Lerp(MonolithConfig.TowerMinRadius, MonolithConfig.TowerMaxRadius, u),
        Kind.Fin => MathUtils.Lerp(MonolithConfig.FinMinRadius, MonolithConfig.FinMaxRadius, u),
        _ => MathUtils.Lerp(MonolithConfig.DomeMinRadius, MonolithConfig.DomeMaxRadius, u),
    };

    /// <summary>
    /// A monolith of the kind at (x, z), <paramref name="scale"/> times its rolled size, or null where its footprint is
    /// wet, ravined, too uneven, too low or has no room under the ceiling. <paramref name="height"/> is its rolled height;
    /// a lesser one (<paramref name="mainHeight"/> over 0) stays under the main one's.
    /// </summary>
    private static Monolith? TryForm(Kind kind, float x, float z, float scale, ulong hash, out int height,
        int mainHeight = 0)
    {
        height = 0;
        float radius, stretch, aspect, shoulderShare, power;
        var u = SplitMix64.Unit(hash, 10);
        radius = RadiusOf(kind, scale, u);
        switch (kind)
        {
            case Kind.Tower:
                stretch = Roll(hash, 11, MonolithConfig.TowerMinStretch, MonolithConfig.TowerMaxStretch);
                aspect = Roll(hash, 12, MonolithConfig.TowerMinAspect, MonolithConfig.TowerMaxAspect);
                (shoulderShare, power) = (MonolithConfig.TowerShoulderShare, 3.5f);
                break;
            case Kind.Fin:
                stretch = Roll(hash, 11, MonolithConfig.FinMinStretch, MonolithConfig.FinMaxStretch);
                aspect = Roll(hash, 12, MonolithConfig.FinMinAspect, MonolithConfig.FinMaxAspect);
                (shoulderShare, power) = (MonolithConfig.FinShoulderShare, 3f);
                break;
            default:
                stretch = Roll(hash, 11, MonolithConfig.DomeMinStretch, MonolithConfig.DomeMaxStretch);
                aspect = Roll(hash, 12, MonolithConfig.DomeMinAspect, MonolithConfig.DomeMaxAspect);
                (shoulderShare, power) = (MonolithConfig.DomeShoulderShare, 2.2f);
                break;
        }

        // The footprint: dry, unravined land of the biomes a monolith stands in, level enough and over the sea
        var footprint = radius * stretch * (1f + MonolithConfig.Lobing) + MonolithConfig.SkirtMaxWidth;
        var low = float.MaxValue;
        var high = float.MinValue;
        const float step = MonolithConfig.SampleStep;
        for (var dx = -footprint; dx <= footprint; dx += step)
        for (var dz = -footprint; dz <= footprint; dz += step)
        {
            if (dx * dx + dz * dz > footprint * footprint) continue;
            float px = x + dx, pz = z + dz;
            if (!Dry(px, pz)) return null;
            var ground = TerrainGenerator.LandHeightAt(px, pz);
            low = MathF.Min(low, ground);
            high = MathF.Max(high, ground);
        }
        if (high - low > MonolithConfig.MaxGroundSpread) return null;
        if (low < WorldGenerationConfig.SeaLevel + MonolithConfig.MinGroundAboveSea) return null;

        var baseY = (int)MathF.Floor(low);
        var rolled = Math.Clamp((int)(aspect * 2f * radius), MonolithConfig.MinHeight, MonolithConfig.MaxHeight);
        // A lesser one never outgrows the main one
        if (mainHeight > 0) rolled = Math.Min((int)(rolled * MathUtils.Lerp(0.85f, 1.1f, Unit(hash, 13))), mainHeight - 6);
        var ceiling = Math.Min((int)WorldGenerationConfig.DynamicReliefCeilingHeight - MonolithConfig.CeilingClearance,
            (int)TerrainGenerator.MountainRockHeight + MonolithConfig.MaxCrownOverRockLine);
        var crown = (int)MathF.Ceiling(high);
        height = Math.Min(rolled, Math.Min(ceiling, baseY + MonolithConfig.BandRoom) - crown);
        if (height < rolled * MonolithConfig.MinHeightShare || height < MonolithConfig.MinHeight * scale) return null;
        var top = crown + height;

        var (sin, cos) = MathF.SinCos(Unit(hash, 14) * MathF.Tau);
        var lean = Unit(hash, 15) * MonolithConfig.MaxLean * MathF.Min(1f, height / 60f);
        // A tower's or a fin's shoulder is tight (a few blocks), a dome's rounds a third of its height
        var shoulder = (int)MathF.Round(kind == Kind.Dome
            ? height * shoulderShare
            : Math.Clamp(radius * shoulderShare, 3f, 7f));
        return new Monolith(x, z, baseY, top, radius, stretch, Unit(hash, 16) * MathF.PI,
            MonolithConfig.MaxBulge * MathUtils.Lerp(0.3f, 1f, Unit(hash, 17)), cos * lean, sin * lean, shoulder, power,
            Roll(hash, 18, MonolithConfig.SkirtMinWidth, MonolithConfig.SkirtMaxWidth) * MathF.Sqrt(scale), hash, GroundAt);
    }

    // A spot a monolith's footprint may cover: dry land of its biomes (not the sea, a wide beach, a wetland, the desert or the
    // Charred land) that no ravine or canyon cuts, since the forms are measured on the land height
    private static bool Dry(float x, float z) =>
        TerrainGenerator.SurfaceWaterWeight(x, z) <= 0f
        && TerrainGenerator.BiomeAt(x, z) is not (Biome.Ocean or Biome.Desert or Biome.Charred or Biome.Swamp
            or Biome.Mangrove or Biome.Beach)
        && TerrainGenerator.CutDepthAt(x, z) == 0;

    // The whole box misses the volcano guards and the erg and every other big landform; the spire clusters and mega
    // arches by LandmarkGap more, so two kinds of landmark never crowd one spot; and the sea
    private static bool Clear(MonolithGroup group)
    {
        var (minX, minZ, maxX, maxZ) = group.Box;
        var nearX = Math.Clamp(0, minX, maxX);
        var nearZ = Math.Clamp(0, minZ, maxZ);
        if ((long)nearX * nearX + (long)nearZ * nearZ
            < (long)MonolithConfig.SpawnClearRadius * MonolithConfig.SpawnClearRadius) return false;
        const int gap = MonolithConfig.LandmarkGap;
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)) return false;
        if (SpireSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)) return false;
        if (SpireFalls.Meets(minX, minZ, maxX, maxZ)) return false;
        if (MegaArchSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)) return false;
        if (SeaCliffSites.Meets(minX, minZ, maxX, maxZ)) return false;
        if (WaterfallSites.Meets(minX, minZ, maxX, maxZ)) return false;
        if (AnomalySites.SmallWaterMeets(minX, minZ, maxX, maxZ)) return false;
        if (FunkyTerrain.Reshapes(minX, minZ, maxX, maxZ, MonolithConfig.FunkySampleBlocks)) return false;
        // No sea column under or beside any monolith of the group (the boulders may roll onto a beach)
        foreach (var form in group.Forms)
            if (SeaReach.Meets((int)form.CenterX, (int)form.CenterZ, (int)MathF.Ceiling(form.FootprintRadius) + 2))
                return false;
        return true;
    }

    // The widest outline a monolith of size scale can roll, before bulge, ribs and skirt
    private static float MaxOutline(float scale) => scale * (1f + MonolithConfig.Lobing) * MathF.Max(
        MonolithConfig.TowerMaxRadius * MonolithConfig.TowerMaxStretch, MathF.Max(
            MonolithConfig.FinMaxRadius * MonolithConfig.FinMaxStretch,
            MonolithConfig.DomeMaxRadius * MonolithConfig.DomeMaxStretch));

    private static float Roll(ulong hash, int index, float min, float max) =>
        MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));

    private static float Unit(ulong hash, int index) => SplitMix64.Unit(hash, index);

    private static int FloorDiv(int v, int d) => (int)MathF.Floor(v / (float)d);
}
