using System;
using System.Numerics;

namespace VoxelEngine.Core;

/// <summary>
/// Exact sRGB transfer functions. CPU colors (sun, ambient, sky palette, fog, tints) are
/// authored in sRGB (display) space and must pass through <see cref="SrgbToLinear(float)"/>
/// before they reach a shader that runs ahead of the tonemap, since the world is lit in
/// linear light. <c>post-fragment.glsl</c> and <c>ui-fragment.glsl</c> carry GLSL twins of
/// <see cref="LinearToSrgb(float)"/>.
/// </summary>
public static class ColorSpace
{
    /// <summary>
    /// sRGB-encoded value to linear light, the exact piecewise decode. Values above 1 take the
    /// power branch, so HDR multipliers (a tint of 1.2) stay monotonic rather than clamping.
    /// </summary>
    public static float SrgbToLinear(float c) =>
        c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

    /// <summary>Linear light to sRGB encoding, the exact inverse of <see cref="SrgbToLinear(float)"/>; negatives clamp to 0.</summary>
    public static float LinearToSrgb(float c)
    {
        if (c <= 0f) return 0f;
        return c <= 0.0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f;
    }

    /// <summary>Per-component <see cref="SrgbToLinear(float)"/>.</summary>
    public static Vector3 SrgbToLinear(Vector3 c) =>
        new(SrgbToLinear(c.X), SrgbToLinear(c.Y), SrgbToLinear(c.Z));

    /// <summary><see cref="LinearToSrgb(float)"/> of <paramref name="c"/>, clamped to 0..1, as the nearest of the 256 byte
    /// levels, read from a table instead of a power per call.</summary>
    public static byte LinearToSrgbByte(float c)
    {
        if (!(c > 0f)) return 0;
        if (c >= 1f) return 255;
        // The level at the slot's low end, then up past every level that starts before c: at most four of them
        int level = SlotLevel[(int)(c * SlotLevel.Length)];
        while (level < 255 && c >= LevelStart[level + 1]) level++;
        return (byte)level;
    }

    // The smallest value each byte level encodes
    private static readonly float[] LevelStart = BuildLevelStarts();

    // The level of the low end of each of 1024 equal slots of 0..1
    private static readonly byte[] SlotLevel = BuildSlotLevels();

    private static float[] BuildLevelStarts()
    {
        var starts = new float[256];
        for (var level = 1; level < 256; level++)
        {
            // The encoding never falls, and neither do a positive float's bits
            var (low, high) = (0, BitConverter.SingleToInt32Bits(1f));
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (NearestLevel(BitConverter.Int32BitsToSingle(middle)) >= level) high = middle;
                else low = middle + 1;
            }

            starts[level] = BitConverter.Int32BitsToSingle(low);
        }

        return starts;
    }

    private static byte[] BuildSlotLevels()
    {
        var levels = new byte[1024];
        for (var slot = 0; slot < levels.Length; slot++) levels[slot] = (byte)NearestLevel((float)slot / levels.Length);
        return levels;
    }

    private static int NearestLevel(float c) => (int)MathF.Round(Math.Clamp(LinearToSrgb(c), 0f, 1f) * 255f);

    /// <summary>Per-component <see cref="LinearToSrgb(float)"/>.</summary>
    public static Vector3 LinearToSrgb(Vector3 c) =>
        new(LinearToSrgb(c.X), LinearToSrgb(c.Y), LinearToSrgb(c.Z));
}
