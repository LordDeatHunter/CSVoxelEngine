using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>
/// Colors the art of a character. A gray texel (R = G = B) is a shade of the chosen color: <see cref="NeutralGray"/> is the color
/// itself, darker grays are its shadows, lighter ones its highlights. A pure blue texel (R = G = 0) is the same in the art's
/// second color, its accent (the iris, a sole, a trim). Any other texel (a buckle, a sole, the white of an eye drawn a hair off
/// gray) stays as it was drawn. GL-free.
/// </summary>
public static class LookTint
{
    /// <summary>The gray that shows the chosen color unchanged.</summary>
    public const byte NeutralGray = 160;

    // How far the darkest shade turns toward blue-violet and the lightest toward warm white, so a ramp shifts in hue
    private const float ShadowTurn = 0.18f;
    private const float LightTurn = 0.72f;
    private static readonly Vector3 ShadowTone = new(0.16f, 0.10f, 0.32f);
    private static readonly Vector3 LightTone = new(1f, 0.97f, 0.88f);

    /// <summary>A copy of <paramref name="pixels"/> (RGBA) with its gray texels in shades of <paramref name="color"/> and its
    /// pure blue ones in shades of <paramref name="accent"/>.</summary>
    public static byte[] Apply(ReadOnlySpan<byte> pixels, Rgba color, Rgba? accent = null)
    {
        var tinted = pixels.ToArray();
        for (var i = 0; i + 3 < tinted.Length; i += 4)
        {
            var (r, g, b) = (tinted[i], tinted[i + 1], tinted[i + 2]);
            if (tinted[i + 3] == 0) continue;
            Rgba shade;
            if (r == g && g == b) shade = Shade(color, g);
            else if (accent is { } other && r == 0 && g == 0) shade = Shade(other, b);
            else continue;
            (tinted[i], tinted[i + 1], tinted[i + 2]) = (shade.R, shade.G, shade.B);
        }
        return tinted;
    }

    /// <summary>Whether any texel of <paramref name="pixels"/> (RGBA) takes the main color; black is black in every color.</summary>
    public static bool TakesColor(ReadOnlySpan<byte> pixels)
    {
        for (var i = 0; i + 3 < pixels.Length; i += 4)
            if (pixels[i + 3] != 0 && pixels[i] != 0 && pixels[i] == pixels[i + 1] && pixels[i + 1] == pixels[i + 2]) return true;
        return false;
    }

    /// <summary>A mask of <paramref name="pixels"/> (RGBA) that is white where a texel takes the accent and black elsewhere.</summary>
    public static byte[] AccentMask(ReadOnlySpan<byte> pixels)
    {
        var mask = new byte[pixels.Length];
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var takes = pixels[i + 3] != 0 && pixels[i] == 0 && pixels[i + 1] == 0 && pixels[i + 2] != 0;
            mask[i] = mask[i + 1] = mask[i + 2] = takes ? byte.MaxValue : (byte)0;
            mask[i + 3] = byte.MaxValue;
        }
        return mask;
    }

    /// <summary>The shade of <paramref name="color"/> a texel of <paramref name="gray"/> shows.</summary>
    public static Rgba Shade(Rgba color, byte gray)
    {
        var full = new Vector3(color.R, color.G, color.B) / byte.MaxValue;
        Vector3 shade;
        if (gray <= NeutralGray)
        {
            var share = gray / (float)NeutralGray;
            var dark = (1f - share) * ShadowTurn;
            shade = full * share * (1f - dark) + ShadowTone * dark * (full.X + full.Y + full.Z) / 3f;
        }
        else
        {
            var share = (gray - NeutralGray) / (float)(byte.MaxValue - NeutralGray);
            shade = Vector3.Lerp(full, Vector3.Max(full, LightTone), share * LightTurn);
        }
        return Rgba.FromFloat(shade.X, shade.Y, shade.Z);
    }
}
