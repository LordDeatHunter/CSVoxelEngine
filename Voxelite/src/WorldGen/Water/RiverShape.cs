using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The irregular course of a Dynamic world's rivers: a river is no longer one width and one depth from source to mouth.
/// Its channel narrows and widens along its course (<see cref="WidthScale"/>), its bed alternates shallow runs with deep
/// pools (<see cref="DepthScale"/>), a second, finer meander warp bends it (<see cref="Meander"/>) with a strength that a
/// slow mask eases between nearly straight reaches and tight bends, and where it runs wide braid islands rise out of it
/// (<see cref="BraidRise"/>). Every term is a smooth function of position, read the same way by every chunk, so a river
/// stays continuous across chunk borders, and its level is untouched (<see cref="HighRivers"/> still owns it). In a Legacy
/// world every scale is exactly 1, the meander the identity and the braid 0, so its rivers keep their bits.
/// </summary>
internal static class RiverShape
{
    /// <summary>The widest a river channel's along-course scale can grow: the band test a caller can make before paying
    /// for the noise.</summary>
    internal const float MaxWidthScale = BigWaterConfig.RiverWidthMax;

    private static bool Active => WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The channel's width scale at (x, z): <see cref="BigWaterConfig.RiverWidthMin"/>..
    /// <see cref="BigWaterConfig.RiverWidthMax"/> along the course, 1 in a Legacy world.</summary>
    internal static float WidthScale(float x, float z)
    {
        if (!Active) return 1f;
        var t = MathUtils.SmoothStep(-0.55f, 0.55f, TerrainNoise.RiverWidthNoise.GetNoise(x, z));
        return MathUtils.Lerp(BigWaterConfig.RiverWidthMin, BigWaterConfig.RiverWidthMax, t);
    }

    /// <summary>The bed depth's scale at (x, z): <see cref="BigWaterConfig.RiverDepthMin"/>..
    /// <see cref="BigWaterConfig.RiverDepthMax"/>, skewed toward shallow so the deep pools stand out; 1 in a Legacy
    /// world.</summary>
    internal static float DepthScale(float x, float z)
    {
        if (!Active) return 1f;
        var t = MathUtils.SmoothStep(-0.3f, 0.7f, TerrainNoise.RiverPoolNoise.GetNoise(x, z));
        return MathUtils.Lerp(BigWaterConfig.RiverDepthMin, BigWaterConfig.RiverDepthMax, t * t);
    }

    /// <summary>
    /// Bends an already warped river lookup (<paramref name="warpedX"/>, <paramref name="warpedZ"/>) by the second
    /// meander warp, scaled by the meander mask read at the column (x, z): between
    /// <see cref="BigWaterConfig.RiverMeanderMin"/> of the warp on a straight reach and all of it on a tightly bending
    /// one. The identity in a Legacy world.
    /// </summary>
    internal static void Meander(float x, float z, ref float warpedX, ref float warpedZ)
    {
        if (!Active) return;
        var strength = MathUtils.Lerp(BigWaterConfig.RiverMeanderMin, 1f,
            MathUtils.SmoothStep(-0.4f, 0.4f, TerrainNoise.RiverMeanderMask.GetNoise(x, z)));
        var mx = warpedX;
        var mz = warpedZ;
        TerrainNoise.RiverMeanderWarp.DomainWarp(ref mx, ref mz);
        warpedX += (mx - warpedX) * strength;
        warpedZ += (mz - warpedZ) * strength;
    }

    /// <summary>
    /// 0..1 how far a braid island lifts the bed at (x, z) out of a channel whose width is
    /// <paramref name="widthShare"/> times the ordinary <see cref="WorldGenerationConfig.RiverWidth"/>: 0 in a channel
    /// narrower than <see cref="BigWaterConfig.BraidStartScale"/> (and in a Legacy world), else where the braid noise
    /// passes <see cref="BigWaterConfig.BraidThreshold"/>, full at <see cref="BigWaterConfig.BraidFull"/>.
    /// </summary>
    internal static float BraidRise(float x, float z, float widthShare)
    {
        if (!Active || widthShare <= BigWaterConfig.BraidStartScale) return 0f;
        var wide = MathUtils.SmoothStep(BigWaterConfig.BraidStartScale, BigWaterConfig.BraidFullScale, widthShare);
        return wide * MathUtils.SmoothStep(BigWaterConfig.BraidThreshold, BigWaterConfig.BraidFull,
            TerrainNoise.RiverBraidNoise.GetNoise(x, z));
    }
}
