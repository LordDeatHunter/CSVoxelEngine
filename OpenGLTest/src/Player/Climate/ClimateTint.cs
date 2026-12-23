using System;

namespace VoxelEngine.Player.Climate;

/// <summary>How strongly a climate gauge tints the screen edge (the vignette's frost rim and heat haze), GL-free:
/// faint while the gauge builds, growing faster toward full, <see cref="ClimateConfig.EdgeTintStrength"/> at full.</summary>
public static class ClimateTint
{
    /// <summary>The 0..1 edge tint of a gauge at <paramref name="gauge"/> (0..1).</summary>
    public static float Strength(float gauge)
    {
        var g = Math.Clamp(gauge, 0f, 1f);
        return ClimateConfig.EdgeTintStrength * g * MathF.Sqrt(g);
    }
}
