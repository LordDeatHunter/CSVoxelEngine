using System;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// GL-free twin of the ore glint in test-fragment.glsl: a <see cref="SurfaceShadingConfig.OreGlintDensity"/>
/// share of an ore tile's texels are sparkle centers, counted only on the grains the material mask paints
/// (<see cref="IsGrain"/>). Each runs its own cycle (<see cref="Cycle"/>) and is lit for
/// <see cref="SurfaceShadingConfig.OreGlintActiveShare"/> of it, stepping through three pixel-art frames
/// (<see cref="Frame"/>): a dot, a plus, and the plus without its center, then dark. <see cref="Level"/> is how
/// bright the center and its four neighbors are in each frame; <see cref="Gate"/> is the sun and distance gate
/// the shader multiplies in. The result is added faintly, in the ore's own hue.
/// </summary>
public static class OreGlint
{
    /// <summary>The frame of a dark sparkle, between its lit windows.</summary>
    public const int Dark = 3;

    /// <summary>Whether a center with material mask <paramref name="mask"/> (the material atlas alpha) is an
    /// ore grain that may sparkle, rather than the stone around it.</summary>
    public static bool IsGrain(float mask) => mask >= SurfaceShadingConfig.OreGlintGrainMask;

    /// <summary>
    /// Where in its cycle a sparkle with hashed <paramref name="periodHash"/> and <paramref name="phaseHash"/>
    /// (both 0..1) is at <paramref name="time"/>, 0..1: the period runs from
    /// <see cref="SurfaceShadingConfig.OreGlintPeriodMinSeconds"/> to <see cref="SurfaceShadingConfig.OreGlintPeriodMaxSeconds"/>.
    /// </summary>
    public static float Cycle(float time, float periodHash, float phaseHash)
    {
        var period = SurfaceShadingConfig.OreGlintPeriodMinSeconds
                     + (SurfaceShadingConfig.OreGlintPeriodMaxSeconds - SurfaceShadingConfig.OreGlintPeriodMinSeconds) * periodHash;
        var c = time / period + phaseHash;
        return c - MathF.Floor(c);
    }

    /// <summary>The frame at <paramref name="cycle"/> (0..1): 0 the dot, 1 the plus, 2 the plus without its
    /// center over the lit window, <see cref="Dark"/> after it.</summary>
    public static int Frame(float cycle) =>
        cycle >= SurfaceShadingConfig.OreGlintActiveShare
            ? Dark
            : Math.Min((int)(cycle / SurfaceShadingConfig.OreGlintActiveShare * 3f), 2);

    /// <summary>How bright, 0..1, the sparkle's <paramref name="center"/> texel (or one of its four neighbors)
    /// is in <paramref name="frame"/>. The shader's <c>OreGlintLevel</c> holds the same table.</summary>
    public static float Level(int frame, bool center) => frame switch
    {
        0 => center ? 0.6f : 0f,
        1 => center ? 1f : 0.45f,
        2 => center ? 0f : 0.3f,
        _ => 0f,
    };

    /// <summary>
    /// How much of a sparkle shows, 0..1: the direct sun the face really gets (<paramref name="skyLight"/>
    /// times a thresholded <paramref name="shadow"/>, which already carries the cloud shadow), the sun on
    /// the face's side (<paramref name="nDotL"/>), the sun's gain and a fade with
    /// <paramref name="distance"/> between the glint's fade distances.
    /// </summary>
    public static float Gate(float skyLight, float shadow, float nDotL, float sunIntensity, float distance) =>
        MathUtils.Clamp01(skyLight)
        * MathUtils.SmoothStep(0.6f, 0.95f, shadow)
        * MathUtils.SmoothStep(0f, 0.15f, nDotL)
        * MathUtils.SmoothStep(0f, 0.2f, sunIntensity)
        * (1f - MathUtils.SmoothStep(SurfaceShadingConfig.OreGlintFadeNearBlocks,
            SurfaceShadingConfig.OreGlintFadeFarBlocks, distance));
}
