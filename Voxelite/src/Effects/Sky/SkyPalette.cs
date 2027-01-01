using System;
using System.Numerics;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// The sky dome's colors for one moment of the day: a zenith, a horizon and an additive dusk
/// glow toward the sun. Computed once a frame on the CPU from the sun's elevation terms and
/// uploaded as uniforms; <see cref="Sample"/> is the C# reference of the GLSL <c>SkySample</c>
/// helper shared by the sky dome, the world fog and the cloud fog, so a fully fogged fragment
/// comes out exactly the color of the dome behind it. By day a deep blue zenith fades to a paler
/// horizon over <see cref="SkyConfig.SkyHorizonBand"/>; the same at every azimuth, except for the
/// sunset glow (<see cref="GlowAmount"/>): a warm band low toward the sun that only lights up while
/// the sun crosses the horizon.
/// </summary>
public readonly record struct SkyPalette(Vector3 Zenith, Vector3 Horizon, Vector3 Glow)
{
    // How far down (the sine of the angle under the horizon) the deep color is in full
    private const float DeepSpan = 0.7f;

    /// <summary>What the dome turns to under the horizon: a color (XYZ) and how much of it straight down (W). No share, the
    /// default, keeps the horizon's color all the way down; among the sky islands, where the gaps between them show it, it is
    /// a deeper blue (<see cref="LayerClimate.Apply"/>), so the depth reads.</summary>
    public Vector4 Deep { get; init; }

    /// <summary>
    /// Builds the palette from <paramref name="dayness"/> (0 night, 1 full day) and
    /// <paramref name="duskAmount"/> (1 with the sun on the horizon, 0 well away from it): the
    /// <see cref="SkyConfig"/> night colors mixed toward the day ones by dayness, then toward the dusk
    /// orange by <c>duskAmount * SkyDuskMix</c> at the horizon and <c>SkyDuskZenithMix</c> overhead.
    /// The colors are sRGB; FrameLighting decodes the result before the dome and the fog read it.
    /// <paramref name="glowAmount"/> (<see cref="GlowAmount"/>, 0..1) scales the warm glow toward
    /// the sun; 0 leaves the sky the same color in every direction.
    /// </summary>
    public static SkyPalette Compute(float dayness, float duskAmount, float glowAmount = 0f)
    {
        var zenith = Vector3.Lerp(SkyConfig.NightSkyZenith, SkyConfig.DaySkyZenith, dayness);
        var horizon = Vector3.Lerp(SkyConfig.NightSkyHorizon, SkyConfig.DaySkyHorizon, dayness);
        zenith = Vector3.Lerp(zenith, SkyConfig.DuskSky, duskAmount * SkyConfig.SkyDuskZenithMix);
        horizon = Vector3.Lerp(horizon, SkyConfig.DuskSky, duskAmount * SkyConfig.SkyDuskMix);
        var glow = SkyConfig.DuskGlow * (SkyConfig.SkyDuskGlowStrength * MathUtils.Clamp01(glowAmount));
        return new SkyPalette(zenith, horizon, glow);
    }

    /// <summary>
    /// How strong the sunset glow is for a sun at sine-elevation <paramref name="sunElevation"/>,
    /// 0..1: zero with the sun at or above <see cref="SkyConfig.SkyGlowAboveSunElevation"/>
    /// (the day sky, no glow) and at or below <see cref="SkyConfig.SkyGlowBelowSunElevation"/>
    /// (night, once the afterglow has faded), rising smoothly to 1 at
    /// <see cref="SkyConfig.SkyGlowPeakSunElevation"/>. The same at dawn, the sun
    /// climbing back through the same band. Below the lower edge the glow is exactly zero, which is
    /// what lets the moon light the world there (<see cref="Moonlight"/>): the world and cloud fog's
    /// SkySample then reads the moon's direction, and with no glow the direction changes nothing.
    /// </summary>
    public static float GlowAmount(float sunElevation) =>
        MathUtils.SmoothStep(SkyConfig.SkyGlowBelowSunElevation, SkyConfig.SkyGlowPeakSunElevation, sunElevation)
        * (1f - MathUtils.SmoothStep(SkyConfig.SkyGlowPeakSunElevation, SkyConfig.SkyGlowAboveSunElevation, sunElevation));

    /// <summary>
    /// The dome's shape constants as the shaders' <c>uSkyShape</c>: (horizon band, haze width,
    /// haze strength, glow exponent).
    /// </summary>
    public static Vector4 Shape => new(
        SkyConfig.SkyHorizonBand,
        SkyConfig.SkyHazeWidth,
        SkyConfig.SkyHazeStrength,
        SkyConfig.SkyGlowExponent);

    /// <summary>
    /// The horizon sample with no glow (facing away from the sun): the flat fog color the
    /// consumers that cannot sample the dome per direction use.
    /// </summary>
    public Vector3 HazedHorizon => Horizon * (1f + SkyConfig.SkyHazeStrength);

    /// <summary>
    /// The dome color in direction <paramref name="dir"/> (need not be normalized in XZ, but
    /// its Y must be the sine of the elevation). Every downward direction clamps to the
    /// horizon at the same azimuth, turned toward <see cref="Deep"/> where that has a share, which is what keeps fogged terrain seamless against the sky.
    /// Twin copies: sky-fragment.glsl, test-fragment.glsl, cloud-fragment.glsl (SkySample) -
    /// change all four together.
    /// </summary>
    public Vector3 Sample(Vector3 dir, Vector3 sunDir)
    {
        var shape = Shape;
        var e = MathF.Max(dir.Y, 0f);
        var az = (dir.X * sunDir.X + dir.Z * sunDir.Z)
                 / MathF.Sqrt(MathF.Max((dir.X * dir.X + dir.Z * dir.Z) * (sunDir.X * sunDir.X + sunDir.Z * sunDir.Z), 1e-6f));
        // MathUtils.SmoothStep clamps through InverseLerp, matching GLSL smoothstep
        var band = MathUtils.SmoothStep(0f, shape.X, e);
        var lobe = MathF.Pow(MathF.Max(az, 0f), shape.W) * (1f - band);
        var haze = shape.Z * (1f - MathUtils.SmoothStep(0f, shape.Y, e));
        var low = Vector3.Lerp(Horizon * (1f + haze), new Vector3(Deep.X, Deep.Y, Deep.Z),
            Deep.W * MathUtils.SmoothStep(0f, DeepSpan, -dir.Y));
        return Vector3.Lerp(low, Zenith, band) + Glow * lobe;
    }
}
