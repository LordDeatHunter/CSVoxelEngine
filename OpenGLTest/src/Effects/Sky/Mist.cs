using System;
using System.Numerics;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// One frame's mist (<see cref="Mist"/>): <see cref="Density"/> per block at the world height <see cref="BaseY"/>,
/// thinning by e every <see cref="HeightBlocks"/> above it, colored <see cref="Color"/> (linear) and never taking more
/// than <see cref="MaxAmount"/> of a pixel. A density of 0 is no mist.
/// </summary>
public readonly record struct MistParams(float Density, float HeightBlocks, float BaseY, Vector3 Color, float MaxAmount)
{
    /// <summary>No mist.</summary>
    public static readonly MistParams None = new(0f, AtmosphereConfig.DefaultMistHeightBlocks, 0f, Vector3.Zero, 0f);

    /// <summary>Whether the frame has any mist worth a pass.</summary>
    public bool Visible => Density > 1e-6f && MaxAmount > 1e-4f;
}

/// <summary>
/// The near-player mist, GL-free twin of <c>mist-fragment.glsl</c> (keep the two in step): an exponential height fog
/// integrated along the view ray, so it lies thick on the ground under the eye and thins upward, fills a valley seen
/// from above (capped at <see cref="AtmosphereConfig.MistBelowBaseCap"/> times the base density) and leaves the first
/// <see cref="AtmosphereConfig.MistStartBlocks"/> in front of the eye clear. Biome ground mist and the weather's both
/// feed it (<c>FrameLighting</c> sums their densities).
/// </summary>
public static class Mist
{
    /// <summary>
    /// How much of a pixel the mist takes, 0..<see cref="MistParams.MaxAmount"/>, along a ray from
    /// <paramref name="eyeY"/> going <paramref name="dirY"/> (the unit view direction's height) for
    /// <paramref name="distance"/> blocks.
    /// </summary>
    public static float Amount(float distance, float eyeY, float dirY, in MistParams p)
    {
        if (!p.Visible) return 0f;
        var d = MathF.Max(distance - AtmosphereConfig.MistStartBlocks, 0f);
        if (d <= 0f) return 0f;
        var b = 1f / MathF.Max(p.HeightBlocks, 0.01f);
        // The height above the base where the misty part of the ray starts
        var h0 = eyeY + dirY * AtmosphereConfig.MistStartBlocks - p.BaseY;
        var startDensity = p.Density * MathF.Exp(-MathF.Max(h0, 0f) * b);
        // The integral of density exp(-b h) along the ray, h = h0 + dirY s, for s in 0..d (the plain d at a level ray)
        var k = dirY * b * d;
        var along = MathF.Abs(k) < 1e-4f ? d : (1f - MathF.Exp(-k)) / (dirY * b);
        var depth = MathF.Min(startDensity * along, p.Density * AtmosphereConfig.MistBelowBaseCap * d);
        return p.MaxAmount * (1f - MathF.Exp(-depth));
    }
}
