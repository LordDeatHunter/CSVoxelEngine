using System;
using VoxelEngine.WorldGen.Wetlands;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// "Double hills", hills on hills (Dynamic only): most temperate hill country (forest, taiga, steppe,
/// savanna) carries stacked hills. A broad, low base swell (hundreds of blocks across) rises out of the
/// valleys; a smaller hill rides on its top (or on the top of an ordinary hill), and a smaller hump again
/// rides on that one, so from a distance a big hill reads as carrying further hills on its back. Each tier
/// is eased in by how high the tier below already stands, so a tier never rises on a valley floor and the
/// valleys between bases stay open. Every tier is a positive field with gentle per-block slopes, so the
/// flanks break into small grassy steps and the term never makes a cliff or an overhang. A pure function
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
    /// The blocks the stacked hills add to the forest profile at (x, z): the base swell, the back hill
    /// where the base or the main hill (<paramref name="mainHill"/>, the main hill's 0..1 share of its full
    /// height) already stands, and the hump where the back hill stands. Never negative, and exactly 0
    /// wherever <see cref="Weight"/> is.
    /// </summary>
    internal static float HeightDelta(float x, float z, float mainHill, in DoubleHillClimate climate)
    {
        var weight = Weight(x, z, climate);
        if (weight <= 0f) return 0f;
        var tiers = Tiers(x, z, mainHill);
        return weight * (tiers.Base * UplandsConfig.DoubleHillBaseAmplitude
                         + tiers.Back * UplandsConfig.DoubleHillBackAmplitude
                         + tiers.Hump * UplandsConfig.DoubleHillHumpAmplitude);
    }

    /// <summary>
    /// The three tiers' 0..1 shares at (x, z), before the regional weight: each tier is its own noise eased
    /// in from 0 (so it is a hill, never a pit) times how high the tier below stands, so it only ever rides
    /// on higher ground.
    /// </summary>
    internal static DoubleHillTiers Tiers(float x, float z, float mainHill)
    {
        var baseShare = MathUtils.SmoothStep(UplandsConfig.DoubleHillBaseStart, UplandsConfig.DoubleHillBaseEnd,
            BaseNoise.GetNoise(x, z));
        // The back hill rides on whichever stands higher here, the base or an ordinary hill
        var carrier = MathF.Max(baseShare, mainHill);
        var onHigh = MathUtils.SmoothStep(UplandsConfig.DoubleHillRideStart, UplandsConfig.DoubleHillRideEnd, carrier);
        var back = onHigh <= 0f ? 0f
            : onHigh * MathUtils.SmoothStep(0f, UplandsConfig.DoubleHillBackKnee, BackNoise.GetNoise(x, z));
        var onBack = MathUtils.SmoothStep(UplandsConfig.DoubleHillRideStart, UplandsConfig.DoubleHillRideEnd, back);
        var hump = onBack <= 0f ? 0f
            : onBack * MathUtils.SmoothStep(0f, UplandsConfig.DoubleHillHumpKnee, HumpNoise.GetNoise(x, z));
        return new DoubleHillTiers(baseShare, back, hump);
    }
}
