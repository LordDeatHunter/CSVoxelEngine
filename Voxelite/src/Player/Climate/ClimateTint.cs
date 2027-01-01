using System;

namespace VoxelEngine.Player.Climate;

/// <summary>How strongly the climate's gauges show on screen, GL-free: the heat haze's edge tint and the frost
/// crystals' growth. Both are faint while the gauge builds and grow faster toward full.</summary>
public static class ClimateTint
{
    /// <summary>The 0..1 heat haze of a heat gauge at <paramref name="gauge"/> (0..1),
    /// <see cref="ClimateConfig.EdgeTintStrength"/> at full.</summary>
    public static float Heat(float gauge)
    {
        var g = Math.Clamp(gauge, 0f, 1f);
        return ClimateConfig.EdgeTintStrength * g * MathF.Sqrt(g);
    }

    /// <summary>The 0..1 frost crystal intensity of a cold gauge at <paramref name="gauge"/> (0..1): nothing below
    /// <see cref="ClimateConfig.FrostVisibleFrom"/>, then the rest of the gauge raised to
    /// <see cref="ClimateConfig.FrostCurveExponent"/>, 1 at full. The cold's slowdown follows the same curve.</summary>
    public static float Frost(float gauge)
    {
        var t = Math.Clamp((gauge - ClimateConfig.FrostVisibleFrom) / (1f - ClimateConfig.FrostVisibleFrom), 0f, 1f);
        return MathF.Pow(t, ClimateConfig.FrostCurveExponent);
    }
}
