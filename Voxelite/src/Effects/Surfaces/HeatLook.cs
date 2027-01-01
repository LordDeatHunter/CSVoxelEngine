using System;
using System.Numerics;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// The C# twin of the shaders' hot metal look (<c>HeatLook</c> in test-fragment.glsl and ui-fragment.glsl, two verbatim
/// copies): a texel's own brightness picks its heat, dull red through orange to yellow, a slow shimmer creeps over the
/// texels, and a share of the metal's hue stays, so metals are told apart while they glow. Works on sRGB colors.
/// </summary>
public static class HeatLook
{
    private const float ShimmerShare = 0.06f;
    private const float HueShare = 0.3f;
    private const float RedAt = 0.35f;
    private const float OrangeAt = 0.7f;

    private static readonly Vector3 Dull = new(0.30f, 0.05f, 0.03f);
    private static readonly Vector3 Red = new(0.78f, 0.17f, 0.05f);
    private static readonly Vector3 Orange = new(0.97f, 0.50f, 0.12f);
    private static readonly Vector3 Yellow = new(1.0f, 0.90f, 0.52f);

    /// <summary>The shimmer over texel <paramref name="texel"/> at <paramref name="time"/> seconds, -1..1.</summary>
    public static float Shimmer(Vector2 texel, float time) =>
        MathF.Sin(time * 1.3f + texel.X * 0.35f + texel.Y * 0.5f) * 0.6f
        + MathF.Sin(time * 2.1f - texel.X * 0.6f + texel.Y * 0.27f) * 0.4f;

    /// <summary>The glow of a heat in 0..1.</summary>
    public static Vector3 Ramp(float heat)
    {
        if (heat < RedAt) return Vector3.Lerp(Dull, Red, heat / RedAt);
        return heat < OrangeAt
            ? Vector3.Lerp(Red, Orange, (heat - RedAt) / (OrangeAt - RedAt))
            : Vector3.Lerp(Orange, Yellow, (heat - OrangeAt) / (1f - OrangeAt));
    }

    /// <summary>What a texel of sRGB color <paramref name="srgb"/> shows while its metal is hot.</summary>
    public static Vector3 Of(Vector3 srgb, Vector2 texel, float time)
    {
        var bright = Vector3.Dot(srgb, new Vector3(0.2126f, 0.7152f, 0.0722f));
        var heat = MathUtils.Clamp01(bright + ShimmerShare * Shimmer(texel, time));
        var hue = srgb / MathF.Max(MathF.Max(srgb.X, MathF.Max(srgb.Y, srgb.Z)), 0.001f);
        return Ramp(heat) * Vector3.Lerp(Vector3.One, hue, HueShare);
    }
}
