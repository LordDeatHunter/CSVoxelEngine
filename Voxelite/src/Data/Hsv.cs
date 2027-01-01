using System;

namespace VoxelEngine.Data;

/// <summary>A color as a color picker shows it: the hue as a share of the color wheel (0 red, a third green, two thirds
/// blue; 1 is red again), how saturated and how bright, all 0..1. GL-free.</summary>
public readonly record struct Hsv(float H, float S, float V)
{
    // The wheel's six edges, each between a primary and a secondary color
    private const int Sectors = 6;

    /// <summary>The color, opaque.</summary>
    public Rgba ToRgb()
    {
        var turn = (H - MathF.Floor(H)) * Sectors;
        var sector = (int)turn;
        var across = turn - sector;
        var low = V * (1f - S);
        var falling = V * (1f - S * across);
        var rising = V * (1f - S * (1f - across));
        return sector switch
        {
            0 => Rgba.FromFloat(V, rising, low),
            1 => Rgba.FromFloat(falling, V, low),
            2 => Rgba.FromFloat(low, V, rising),
            3 => Rgba.FromFloat(low, falling, V),
            4 => Rgba.FromFloat(rising, low, V),
            _ => Rgba.FromFloat(V, low, falling),
        };
    }

    /// <summary><paramref name="color"/> on the wheel. A gray has no hue and black no saturation either; they keep
    /// those of <paramref name="near"/>, so a picker's handles stay where they were.</summary>
    public static Hsv FromRgb(Rgba color, Hsv near = default)
    {
        float max = Math.Max(color.R, Math.Max(color.G, color.B));
        float spread = max - Math.Min(color.R, Math.Min(color.G, color.B));
        if (max == 0f) return near with { V = 0f };
        var bright = max / byte.MaxValue;
        if (spread == 0f) return new Hsv(near.H, 0f, bright);

        var turn = color.R >= max ? (color.G - color.B) / spread
            : color.G >= max ? 2f + (color.B - color.R) / spread
            : 4f + (color.R - color.G) / spread;
        if (turn < 0f) turn += Sectors;
        return new Hsv(turn / Sectors, spread / max, bright);
    }
}
