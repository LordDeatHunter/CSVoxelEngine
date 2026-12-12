using System;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// "Double hills" (Dynamic only): in temperate hill country a smaller hill rides on the back of an
/// existing one, so a low rise carries a second, larger-looking hump further up, and the slopes break
/// into many small grassy steps. A regional mask picks where the shape lives; inside it the main hill is
/// flattened a little and a smaller-scale positive field is added, scaled by how much hill already stands
/// there, so the stack stays modest and valleys stay flat. A pure function of (x, z) and the seed: the
/// term is exactly 0 outside its mask (and on arid, jungle and highland ground), so untouched land
/// keeps its bits.
/// </summary>
internal static class DoubleHills
{
    private static FastNoiseLite MaskNoise = null!;
    private static FastNoiseLite BackNoise = null!;

    static DoubleHills() => Reseed();

    /// <summary>Rebuilds the noises from the world seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        MaskNoise = TerrainGenerator.MakeNoise(UplandsConfig.DoubleHillMaskSeedOffset,
            UplandsConfig.DoubleHillMaskFrequency);
        BackNoise = TerrainGenerator.MakeNoise(UplandsConfig.DoubleHillBackSeedOffset,
            UplandsConfig.DoubleHillBackFrequency, UplandsConfig.DoubleHillBackOctaves);
    }

    /// <summary>
    /// 0..1 how strongly (x, z) wears double hills: the regional mask times the temperate share (no
    /// arid, jungle or highland weight). The spawn clearing does not apply: the shape is ordinary hill
    /// country, never taller than a hill and its back hill.
    /// </summary>
    internal static float Weight(float x, float z, float aridWeight, float jungleWeight, float highland)
    {
        var region = UplandsConfig.DoubleHillsEnabled * MathUtils.SmoothStep(UplandsConfig.DoubleHillMaskStart,
            UplandsConfig.DoubleHillMaskEnd, MaskNoise.GetNoise(x, z));
        if (region <= 0f) return 0f;
        return region * (1f - aridWeight) * (1f - jungleWeight) * (1f - highland);
    }

    /// <summary>
    /// The blocks the double hills add to the forest profile at (x, z): the back hill where the main hill
    /// (<paramref name="hill"/> times <paramref name="hillMask"/>, both 0..1) already stands, less a share of
    /// the main hill's own height (<paramref name="hill"/> * HillAmplitude * <paramref name="hillMask"/> *
    /// <paramref name="hillScale"/>). Exactly 0 wherever <see cref="Weight"/> is.
    /// </summary>
    internal static float HeightDelta(float x, float z, float hill, float hillMask, float hillScale,
        float aridWeight, float jungleWeight, float highland)
    {
        var weight = Weight(x, z, aridWeight, jungleWeight, highland);
        if (weight <= 0f) return 0f;
        var onHill = MathUtils.SmoothStep(UplandsConfig.DoubleHillOnHillStart, UplandsConfig.DoubleHillOnHillEnd,
            hill * hillMask);
        var back = MathUtils.SmoothStep(0f, UplandsConfig.DoubleHillBackKnee, BackNoise.GetNoise(x, z));
        var mainHill = hill * WorldGenerationConfig.HillAmplitude * hillMask * hillScale;
        return weight * (onHill * back * UplandsConfig.DoubleHillBackAmplitude
                         - UplandsConfig.DoubleHillMainFlatten * mainHill);
    }
}
