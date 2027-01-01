using System;
using System.Numerics;

namespace VoxelEngine.Entities;

/// <summary>
/// How far a dead body has decayed, drawn on its skin's own texel grid (<c>Decay</c> in test-fragment.glsl, the dissolve in
/// shadow-fragment.glsl too): it withers from the tips of its parts inward, its saturation first and then toward a color; moss
/// and small blossoms grow over it from the ground up; and it comes apart texel by texel, from its top down. The default
/// value is a whole body. A mob gives one a part (<see cref="RiggedMob.DecayOf"/>) and the passes write it into the part's
/// instance record, so any mob can use it. GL-free, the twin of the shaders' dissolve.
/// </summary>
/// <param name="Wither">rgb the linear color it withers to, a how far, 0..1.</param>
/// <param name="Overgrowth">How far moss has grown over it, 0..1.</param>
/// <param name="Dissolve">How far it has come apart, 0 whole to 1 gone.</param>
/// <param name="Bottom">The world height the dissolve ends and the overgrowth begins at.</param>
/// <param name="Top">The world height the dissolve begins and the overgrowth ends at.</param>
/// <param name="Edge">rgb the linear color of the texels about to go, a how much they glow.</param>
public readonly record struct BodyDecay(Vector4 Wither, float Overgrowth, float Dissolve, float Bottom, float Top, Vector4 Edge)
{
    /// <summary>The share of its height over which the dissolve is ragged: <c>DissolveRagged</c> in the shaders.</summary>
    public const float Ragged = 0.35f;

    // So far under everything that no height tells one texel from another
    private const float Nowhere = -1e6f;

    /// <summary>A body with <paramref name="share"/> of its texels gone all over it, whatever their height, and the ones that
    /// go next in <paramref name="edge"/>.</summary>
    public static BodyDecay Scattered(float share, Vector4 edge) =>
        new(Vector4.Zero, 0f, share * Ragged / (1f + Ragged), Nowhere * 2f, Nowhere, edge);

    /// <summary>How far past a texel at <paramref name="height"/> the dissolve is, whose crumb is as loose as
    /// <paramref name="noise"/> (0 goes first, 1 last): over 0 it is gone, just under 0 it is about to go.</summary>
    public float DepthAt(float height, float noise)
    {
        var down = MathUtils.Clamp01((Top - height) / MathF.Max(Top - Bottom, 0.01f));
        return Dissolve * (1f + Ragged) - down - noise * Ragged;
    }

    /// <summary>The linear color a texel of <paramref name="linear"/> has once it is withered through.</summary>
    public Vector3 Withered(Vector3 linear)
    {
        var lum = Vector3.Dot(linear, new Vector3(0.2126f, 0.7152f, 0.0722f));
        var dry = Vector3.Lerp(new Vector3(Wither.X, Wither.Y, Wither.Z) * (0.12f + 2.3f * MathF.Sqrt(lum)), linear, 0.14f);
        return Vector3.Lerp(linear, dry, Wither.W);
    }
}
