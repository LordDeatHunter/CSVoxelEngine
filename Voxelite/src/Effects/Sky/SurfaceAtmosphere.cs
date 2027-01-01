using System;
using System.Numerics;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// A surface biome's own air (<see cref="SurfaceClimate"/>): the sky's hue (sRGB) and how far its zenith and its
/// horizon move toward that hue at their own brightness (the dome, the distant fog and the clear color all read
/// them), the dry fog's near and far distances in blocks, and its ground mist: a density per block at the mist's base,
/// the height in blocks over which it thins out, its hue (sRGB) and how far the mist's color (the horizon's) moves
/// toward it, and how much thicker it lies around dawn and dusk. <see cref="Neutral"/> changes nothing.
/// </summary>
public readonly record struct SurfaceAtmosphere(Vector3 SkyHue, float ZenithMix, float HorizonMix, float FogNearBlocks,
    float FogFarBlocks, float MistDensity, float MistHeightBlocks, Vector3 MistHue, float MistHueMix,
    float TwilightMistBoost)
{
    /// <summary>The plain sky: no hue shift, the default fog range and no mist.</summary>
    public static readonly SurfaceAtmosphere Neutral = new(Vector3.One, 0f, 0f, LightingConfig.FogNearBlocks,
        LightingConfig.FogFarBlocks, 0f, AtmosphereConfig.DefaultMistHeightBlocks, Vector3.One, 0f, 1f);

    /// <summary>Every field moved from <paramref name="a"/> toward <paramref name="b"/> by <paramref name="t"/>.</summary>
    public static SurfaceAtmosphere Lerp(in SurfaceAtmosphere a, in SurfaceAtmosphere b, float t) => new(
        Vector3.Lerp(a.SkyHue, b.SkyHue, t),
        MathUtils.Lerp(a.ZenithMix, b.ZenithMix, t),
        MathUtils.Lerp(a.HorizonMix, b.HorizonMix, t),
        MathUtils.Lerp(a.FogNearBlocks, b.FogNearBlocks, t),
        MathUtils.Lerp(a.FogFarBlocks, b.FogFarBlocks, t),
        MathUtils.Lerp(a.MistDensity, b.MistDensity, t),
        MathUtils.Lerp(a.MistHeightBlocks, b.MistHeightBlocks, t),
        Vector3.Lerp(a.MistHue, b.MistHue, t),
        MathUtils.Lerp(a.MistHueMix, b.MistHueMix, t),
        MathUtils.Lerp(a.TwilightMistBoost, b.TwilightMistBoost, t));

    /// <summary>
    /// <paramref name="color"/> moved toward <paramref name="hue"/> by <paramref name="amount"/>, the hue scaled to
    /// the color's own luminance times <paramref name="brightness"/> first, so a tint shifts the color without lighting
    /// up the night; clamped to 1. Works the same on sRGB and linear colors.
    /// </summary>
    public static Vector3 TowardHue(Vector3 color, Vector3 hue, float amount, float brightness = 1f)
    {
        if (amount <= 0f) return color;
        var target = hue * (Luma(color) / MathF.Max(Luma(hue), 1e-4f) * brightness);
        return Vector3.Min(Vector3.Lerp(color, target, MathUtils.Clamp01(amount)), Vector3.One);
    }

    /// <summary>The Rec. 601 luminance of <paramref name="c"/>.</summary>
    public static float Luma(Vector3 c) => Vector3.Dot(c, new Vector3(0.299f, 0.587f, 0.114f));
}
