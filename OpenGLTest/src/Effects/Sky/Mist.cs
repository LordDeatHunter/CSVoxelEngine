using System;
using System.Numerics;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// One frame's mist (<see cref="Mist"/>): <see cref="Density"/> per block at the ground, thinning by e every
/// <see cref="HeightBlocks"/> above it, colored <see cref="Color"/> (linear) and never taking more than
/// <see cref="MaxAmount"/> of a pixel. A density of 0 is no mist. <see cref="PoolShare"/> (0..1) is the part of the
/// density that pools: it lies on the world height <see cref="BaseY"/> (the ground under the eye) and fills a valley
/// below it, as a weather mist does; the rest is a ground mist that hugs whatever ground the ray reaches, so a valley
/// seen from a hill is no mistier than the ground at the eye's own level.
/// </summary>
public readonly record struct MistParams(float Density, float HeightBlocks, float BaseY, Vector3 Color, float MaxAmount,
    float PoolShare = 0f)
{
    /// <summary>No mist.</summary>
    public static readonly MistParams None = new(0f, AtmosphereConfig.DefaultMistHeightBlocks, 0f, Vector3.Zero, 0f);

    /// <summary>Whether the frame has any mist worth a pass.</summary>
    public bool Visible => Density > 1e-6f && MaxAmount > 1e-4f;
}

/// <summary>
/// The near-player mist, GL-free twin of <c>mist-fragment.glsl</c> (keep the two in step): an exponential height fog
/// integrated along the view ray, so it lies thick on the ground and thins upward, and leaves the first
/// <see cref="AtmosphereConfig.MistStartBlocks"/> in front of the eye clear. Its two parts share the falloff: the
/// pooling part (<see cref="MistParams.PoolShare"/>, the weather's) lies on the ground under the eye and fills a valley
/// seen from above (capped at <see cref="AtmosphereConfig.MistBelowBaseCap"/> times the base density); the ground part
/// (a biome's own) lies on the lower of that ground and the point the ray ends at, so looking down from a hill the ray
/// crosses the clear air over the valley and only its end runs through the mist on the valley floor. Biome ground mist
/// and the weather's both feed it (<c>EyeAtmosphere.MistFor</c> sums their densities).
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
        // The height where the misty part of the ray starts, and the ground the ground part lies on: the lower of the
        // ground under the eye and the ray's end, so a ray down into a valley ends in the mist rather than below it
        var startY = eyeY + dirY * AtmosphereConfig.MistStartBlocks;
        var ground = MathF.Min(p.BaseY, eyeY + dirY * distance);
        var pool = MathUtils.Clamp01(p.PoolShare);
        var depth = HeightFog(d, startY - ground, dirY, b, p.Density * (1f - pool), 1f)
                    + HeightFog(d, startY - p.BaseY, dirY, b, p.Density * pool, AtmosphereConfig.MistBelowBaseCap);
        return p.MaxAmount * (1f - MathF.Exp(-depth));
    }

    // The optical depth of density exp(-b h) along a ray starting h0 above its base and climbing dirY per block, for
    // d blocks (the plain d at a level ray), never more than cap times the base density along the whole ray
    private static float HeightFog(float d, float h0, float dirY, float b, float density, float cap)
    {
        var startDensity = density * MathF.Exp(-MathF.Max(h0, 0f) * b);
        var k = dirY * b * d;
        var along = MathF.Abs(k) < 1e-4f ? d : (1f - MathF.Exp(-k)) / (dirY * b);
        return MathF.Min(startDensity * along, density * cap * d);
    }

    /// <summary>
    /// How much of a pixel <paramref name="distance"/> blocks away the uniform veil takes,
    /// 0..<see cref="MistVeil.MaxAmount"/>: the plain Beer-Lambert share of a constant density, from the eye on.
    /// </summary>
    public static float VeilAmount(float distance, in MistVeil v) =>
        v.Visible ? v.MaxAmount * (1f - MathF.Exp(-v.Density * MathF.Max(distance, 0f))) : 0f;

    /// <summary>
    /// The pass's one output for a pixel: the height mist (<paramref name="mistColor"/> taking
    /// <paramref name="mistAmount"/>) with the veil (<paramref name="veilColor"/>, <paramref name="veilAmount"/>) laid
    /// over it, as a single color and share for the (SrcAlpha, OneMinusSrcAlpha) blend. Blending the result over a
    /// scene gives exactly what blending the mist and then the veil would.
    /// </summary>
    public static (Vector3 Color, float Amount) Compose(Vector3 mistColor, float mistAmount, Vector3 veilColor,
        float veilAmount)
    {
        var amount = 1f - (1f - mistAmount) * (1f - veilAmount);
        if (amount <= 1e-6f) return (Vector3.Zero, 0f);
        return ((mistColor * (mistAmount * (1f - veilAmount)) + veilColor * veilAmount) / amount, amount);
    }
}
