using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The big river stretches of a Dynamic world: where a slow mask (<see cref="TerrainNoise.BigRiverMask"/>) opens over a
/// river, its channel widens, its bed deepens and its valley broadens, so the river swells into a wide, deep water
/// between gently sloped banks and narrows again further along. Wet climates take the full swelling and dry ones
/// <see cref="BigWaterConfig.BigRiverDryShare"/> of it (read through the one climate sample,
/// <see cref="BiomeClassifier.SampleClimate"/>), so a jungle or forest river runs broader than a steppe one. Every
/// scale is a smooth function of position, so a river stays continuous across chunks and its level is untouched: it
/// still stands at its own level (the sea's, or a great lake's ramp), so it meets the sea at sea level. The grade is
/// exactly 0 in a Legacy world and wherever the mask is closed, where every river reads its old width and depth.
/// </summary>
internal static class BigRivers
{
    /// <summary>The widest a river channel can grow, as a share of <see cref="WorldGenerationConfig.RiverWidth"/>: the
    /// band test a caller can make before paying for the grade.</summary>
    internal const float MaxWidthScale = BigWaterConfig.BigRiverWidthScale;

    /// <summary>The widest a river valley can grow, as a share of <see cref="WorldGenerationConfig.RiverValleyWidth"/>.</summary>
    internal const float MaxValleyScale = BigWaterConfig.BigRiverValleyScale;

    /// <summary>0..1 how big a river is at (x, z): 0 for an ordinary river (and everywhere in a Legacy world), 1 for a
    /// full big river in a wet climate.</summary>
    internal static float Grade(float x, float z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        var mask = MathUtils.SmoothStep(BigWaterConfig.BigRiverMaskStart, BigWaterConfig.BigRiverMaskEnd,
            TerrainNoise.BigRiverMask.GetNoise(x, z));
        if (mask <= 0f) return 0f;
        BiomeClassifier.SampleClimate(x, z, out _, out var humidity);
        return mask * MathUtils.Lerp(BigWaterConfig.BigRiverDryShare, 1f, BiomeClassifier.WetnessOf(humidity));
    }

    /// <summary>The channel's width in ridge-noise units at this grade.</summary>
    internal static float ChannelWidth(float grade) =>
        WorldGenerationConfig.RiverWidth * (1f + (MaxWidthScale - 1f) * grade);

    /// <summary>The valley's half-width in ridge-noise units at this grade.</summary>
    internal static float ValleyWidth(float grade) =>
        WorldGenerationConfig.RiverValleyWidth * (1f + (MaxValleyScale - 1f) * grade);

    /// <summary>The share of the valley that is flat floodplain at this grade: the ordinary share, grown with the
    /// channel's share of the valley so a wide channel still has a floodplain beside it.</summary>
    internal static float FloodplainShare(float grade) =>
        MathF.Min(0.9f, WorldGenerationConfig.RiverFloodplainShare
                        * (ChannelWidth(grade) / WorldGenerationConfig.RiverWidth)
                        / (ValleyWidth(grade) / WorldGenerationConfig.RiverValleyWidth));

    /// <summary>How deep under its level the river's bed is cut at (x, z).</summary>
    internal static float BedDepth(float x, float z) =>
        MathUtils.Lerp(WorldGenerationConfig.RiverBedDepth, BigWaterConfig.BigRiverBedDepth, Grade(x, z));
}
