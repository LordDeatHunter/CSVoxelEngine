using System;
using VoxelEngine.WorldGen.Wetlands;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// "Double hills", hills on hills (Dynamic only): most temperate hill country (forest, taiga, steppe,
/// savanna) carries stacked hills. A broad base swell (hundreds of blocks across) rises out of the valleys
/// and flattens into a crest; a smaller hill rises from the middle of that crest, leaving a bench round it,
/// and a smaller hump again from the middle of that hill's crest, so from a distance a big hill reads as
/// carrying further hills on its shoulders. A tier never rises on a valley floor and the valleys between
/// bases stay open. Every tier is a positive field with walkable per-block slopes, so the flanks break into
/// grassy steps and the term never makes a cliff or an overhang. A pure function
/// of (x, z) and the seed: the term is exactly 0 outside its regional mask and on desert, jungle,
/// highland, wetland and sea ground and in the spawn clearing, so untouched land keeps its bits.
/// </summary>
internal static class DoubleHills
{
    private static FastNoiseLite MaskNoise = null!;
    private static FastNoiseLite BaseNoise = null!;
    private static FastNoiseLite BackNoise = null!;
    private static FastNoiseLite HumpNoise = null!;

    static DoubleHills() => Reseed();

    /// <summary>Rebuilds the noises from the world seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        MaskNoise = TerrainGenerator.MakeNoise(UplandsConfig.DoubleHillMaskSeedOffset,
            UplandsConfig.DoubleHillMaskFrequency);
        BaseNoise = TerrainGenerator.MakeNoise(UplandsConfig.DoubleHillBaseSeedOffset,
            UplandsConfig.DoubleHillBaseFrequency);
        BackNoise = TerrainGenerator.MakeNoise(UplandsConfig.DoubleHillBackSeedOffset,
            UplandsConfig.DoubleHillBackFrequency, UplandsConfig.DoubleHillBackOctaves);
        HumpNoise = TerrainGenerator.MakeNoise(UplandsConfig.DoubleHillHumpSeedOffset,
            UplandsConfig.DoubleHillHumpFrequency);
    }

    /// <summary>
    /// 0..1 how strongly (x, z) wears stacked hills: the regional mask times the temperate land share (no
    /// desert, jungle, highland, wetland or sea weight), eased down a little on semi-dry plains, and faded out
    /// in the Dynamic spawn clearing (<see cref="TerrainRelief.DynamicSpawnClear"/>) so the spawn stays a lowland.
    /// </summary>
    internal static float Weight(float x, float z, in DoubleHillClimate climate)
    {
        var region = UplandsConfig.DoubleHillsEnabled * MathUtils.SmoothStep(UplandsConfig.DoubleHillMaskStart,
            UplandsConfig.DoubleHillMaskEnd, MaskNoise.GetNoise(x, z));
        if (region <= 0f) return 0f;
        return region * TerrainRelief.DynamicSpawnClear(x, z) * (1f - climate.Ocean) * (1f - climate.Desert) * (1f - climate.Jungle)
               * (1f - climate.Highland) * (1f - Wetland.ShapeShare(climate.Wetland))
               * (1f - UplandsConfig.DoubleHillAridReduction * climate.Arid);
    }

    /// <summary>
    /// The blocks the stacked hills add to the forest profile at (x, z): the base swell, the back hill on the base's
    /// crest and the hump on the back hill's crest. Never negative, and exactly 0 wherever <see cref="Weight"/> is.
    /// </summary>
    internal static float HeightDelta(float x, float z, in DoubleHillClimate climate)
    {
        var weight = Weight(x, z, climate);
        if (weight <= 0f) return 0f;
        var tiers = Tiers(x, z);
        return weight * (tiers.Base * UplandsConfig.DoubleHillBaseAmplitude
                         + tiers.Back * UplandsConfig.DoubleHillBackAmplitude
                         + tiers.Hump * UplandsConfig.DoubleHillHumpAmplitude);
    }

    /// <summary>
    /// The three tiers' 0..1 shares at (x, z), before the regional weight. Each tier's profile is a smoothstep of its
    /// own noise, so it has a flank and a flat crest; the next tier only rises where the tier below's noise has climbed
    /// well past its crest's edge, so it stands centered on that crest with a bench of plain crest round it.
    /// </summary>
    internal static DoubleHillTiers Tiers(float x, float z)
    {
        var baseNoise = BaseNoise.GetNoise(x, z);
        var baseShare = MathUtils.SmoothStep(UplandsConfig.DoubleHillBaseStart, UplandsConfig.DoubleHillBaseEnd,
            baseNoise);
        var onBase = MathUtils.SmoothStep(UplandsConfig.DoubleHillBackRideStart, UplandsConfig.DoubleHillBackRideEnd,
            baseNoise);
        if (onBase <= 0f) return new DoubleHillTiers(baseShare, 0f, 0f);
        var backNoise = BackNoise.GetNoise(x, z);
        var back = onBase * MathUtils.SmoothStep(UplandsConfig.DoubleHillBackStart, UplandsConfig.DoubleHillBackEnd,
            backNoise);
        var onBack = onBase * MathUtils.SmoothStep(UplandsConfig.DoubleHillHumpRideStart,
            UplandsConfig.DoubleHillHumpRideEnd, backNoise);
        var hump = onBack <= 0f ? 0f
            : onBack * MathUtils.SmoothStep(UplandsConfig.DoubleHillHumpStart, UplandsConfig.DoubleHillHumpEnd,
                HumpNoise.GetNoise(x, z));
        return new DoubleHillTiers(baseShare, back, hump);
    }
}
