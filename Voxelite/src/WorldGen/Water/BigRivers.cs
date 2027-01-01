using System;
using VoxelEngine.WorldGen.RiverCountry;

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
    /// full big river in a wet climate. The jungle's river country has none under
    /// <see cref="RiverCountryConfig.MinGrade"/>.</summary>
    internal static float Grade(float x, float z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        var least = RiverCountryConfig.MinGrade * JungleRivers.Opening(x, z);
        var mask = MathUtils.SmoothStep(BigWaterConfig.BigRiverMaskStart, BigWaterConfig.BigRiverMaskEnd,
            TerrainNoise.BigRiverMask.GetNoise(x, z));
        if (mask <= 0f) return least;
        BiomeClassifier.SampleClimate(x, z, out _, out var humidity);
        return MathF.Max(least,
            mask * MathUtils.Lerp(BigWaterConfig.BigRiverDryShare, 1f, BiomeClassifier.WetnessOf(humidity)));
    }

    /// <summary>The channel's width in ridge-noise units at this grade.</summary>
    internal static float ChannelWidth(float grade) =>
        WorldGenerationConfig.RiverWidth * (1f + (MaxWidthScale - 1f) * grade);

    /// <summary>The valley's half-width in ridge-noise units at this grade.</summary>
    internal static float ValleyWidth(float grade) =>
        WorldGenerationConfig.RiverValleyWidth * (1f + (MaxValleyScale - 1f) * grade);

    /// <summary>The channel's width in ridge-noise units at (x, z) for this grade: <see cref="ChannelWidth"/> scaled
    /// along the course (<see cref="RiverShape.WidthScale"/>, 1 in a Legacy world).</summary>
    internal static float ChannelWidthAt(float x, float z, float grade) =>
        ChannelWidth(grade) * RiverShape.WidthScale(x, z);

    /// <summary>The share of the valley that is flat floodplain at this grade and along-course width scale: the
    /// ordinary share, grown with the channel's share of the valley so a wide channel still has a floodplain beside
    /// it.</summary>
    internal static float FloodplainShare(float grade, float widthScale = 1f) =>
        MathF.Min(0.9f, WorldGenerationConfig.RiverFloodplainShare
                        * (ChannelWidth(grade) * widthScale / WorldGenerationConfig.RiverWidth)
                        / (ValleyWidth(grade) / WorldGenerationConfig.RiverValleyWidth));

    /// <summary>How deep under its <paramref name="level"/> the river's bed is cut at (x, z): the grade's depth scaled by the pools along
    /// the course (<see cref="RiverShape.DepthScale"/>), and lifted over the level where a braid island rises out of a
    /// wide channel (<see cref="RiverShape.BraidRise"/>; negative there, so the island's top stands dry), sinking again by
    /// <paramref name="mouth"/> (<see cref="RiverMouth.Share"/>) so none stands in a river's mouth. The jungle's
    /// river country has its own runs, fords and small islands (<see cref="JungleRivers"/>). Exactly
    /// <see cref="WorldGenerationConfig.RiverBedDepth"/> in a Legacy world.</summary>
    internal static float BedDepth(float x, float z, int level, float mouth)
    {
        var grade = Grade(x, z);
        var depth = MathUtils.Lerp(WorldGenerationConfig.RiverBedDepth, BigWaterConfig.BigRiverBedDepth, grade)
                    * RiverShape.DepthScale(x, z);
        depth = JungleRivers.BedDepth(x, z, depth, level > WorldGenerationConfig.SeaLevel);
        var share = ChannelWidthAt(x, z, grade) / WorldGenerationConfig.RiverWidth;
        var braid = RiverShape.BraidRise(x, z, share) * (1f - mouth) * (1f - JungleRivers.Opening(x, z));
        if (braid > 0f) depth = MathUtils.Lerp(depth, -BigWaterConfig.BraidCrest, braid);
        var island = JungleRivers.IslandRise(x, z, share) * (1f - mouth);
        return island > 0f ? MathUtils.Lerp(depth, MathF.Min(depth, -RiverCountryConfig.IslandCrest), island) : depth;
    }
}
