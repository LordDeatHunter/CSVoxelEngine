using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Where a Dynamic world's river meets the sea. The ocean biome begins at
/// <see cref="WorldGenerationConfig.OceanShoreWeight"/>, but its ground only slopes under the waterline some blocks
/// further out, so a river cut on land alone ended against an unbroken strip of beach. This owns how the river changes
/// across that belt, as smooth functions of the column's folded ocean weight: its channel widens
/// (<see cref="WidthScale"/>), its rarity mask eases open (<see cref="MaskOpening"/>) and its carve gains strength
/// (<see cref="Strength"/>), all growing toward the sea, so a river still running at the coast line runs on through the
/// beach and its banks open out; its braid islands sink (<see cref="Share"/>) and past the shore the carve fades out on
/// the sea floor. These are the identity at an ocean weight up to <see cref="BigWaterConfig.MouthStart"/>, and the climb a
/// river dries out by (<see cref="ClimbHeight"/>) wherever the sea has no weight at all, so inland rivers keep their bits;
/// a Legacy world keeps every river's.
/// </summary>
internal static class RiverMouth
{
    /// <summary>0..1 how far into its mouth a river is at this ocean weight: 0 inland and out at sea, 1 from the coast
    /// line on.</summary>
    internal static float Share(float oceanWeight) =>
        InBelt(oceanWeight)
            ? MathUtils.SmoothStep(BigWaterConfig.MouthStart, BigWaterConfig.MouthEnd, oceanWeight)
            : 0f;

    /// <summary>The factor a river's channel widens by: 1 inland, <see cref="BigWaterConfig.MouthWidthScale"/> where the
    /// beach meets the water.</summary>
    internal static float WidthScale(float oceanWeight) =>
        InBelt(oceanWeight)
            ? MathUtils.Lerp(1f, BigWaterConfig.MouthWidthScale,
                MathUtils.SmoothStep(BigWaterConfig.MouthStart, BigWaterConfig.MouthWidthEnd, oceanWeight))
            : 1f;

    /// <summary>What the river's rarity noise is raised by, so a river whose mask is closing just behind the beach still
    /// reaches the sea.</summary>
    internal static float MaskOpening(float oceanWeight) => BigWaterConfig.MouthMaskOpening * Share(oceanWeight);

    /// <summary>The share of the river's carve (<paramref name="river"/>, 0..1) that cuts at this ocean weight: itself
    /// inland, up to <see cref="BigWaterConfig.MouthStrength"/> times it at the coast line, and fading to 0 on the sea
    /// floor between <see cref="BigWaterConfig.MouthSeaStart"/> and <see cref="BigWaterConfig.MouthSeaEnd"/>.</summary>
    internal static float Strength(float river, float oceanWeight)
    {
        var share = Share(oceanWeight);
        if (share <= 0f) return river;
        return MathUtils.Lerp(river, MathF.Min(1f, river * BigWaterConfig.MouthStrength), share)
               * (1f - MathUtils.SmoothStep(BigWaterConfig.MouthSeaStart, BigWaterConfig.MouthSeaEnd, oceanWeight));
    }

    /// <summary>The height a river measures its climb on: the forest profile <paramref name="land"/> lowered the way the
    /// ocean ramp lowers it, so a river is not dried out by high land the coast has already brought down. The land itself
    /// at an ocean weight of 0 and in a Legacy world.</summary>
    internal static float ClimbHeight(float land, float oceanWeight)
    {
        if (oceanWeight <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return land;
        var ramp = MathUtils.Lerp(WorldGenerationConfig.OceanShoreHeight, WorldGenerationConfig.DynamicOceanFloorHeight,
            MathF.Pow(oceanWeight, WorldGenerationConfig.OceanDepthExponent));
        return MathUtils.Lerp(land, ramp, oceanWeight);
    }

    private static bool InBelt(float oceanWeight) =>
        oceanWeight > BigWaterConfig.MouthStart && oceanWeight < BigWaterConfig.MouthSeaEnd
        && WorldSeed.Profile == WorldGenProfile.Dynamic;
}
