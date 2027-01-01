using System;
using System.Numerics;

namespace VoxelEngine.Particles.LavaStirs;

/// <summary>
/// One disturbance of a lava surface, as the lava shader takes it (GL-free): a disc of <see cref="Radius"/> round
/// <see cref="Center"/>, or, with a <see cref="RingRadius"/>, a band <see cref="RingWidth"/> either side of that radius.
/// Inside it the surface heaves by <see cref="Heave"/> blocks (down when negative), the lava's texture is dragged along
/// <see cref="Flow"/> and turned round the center by <see cref="Swirl"/> (both in blocks of drag at full weight), and
/// <see cref="Heat"/> (0..1) tears that share of the crust open to the glow under it. The weight falls from 1 at the
/// middle (the disc's center, the band's own radius) to 0 at the edge: <see cref="Weight"/>, the twin of
/// <c>LavaStirWeight</c> in <c>test-vertex.glsl</c> and <c>test-fragment.glsl</c>.
/// </summary>
public readonly record struct LavaStir(Vector3 Center, float Radius, Vector2 Flow, float Swirl, float Heave, float Heat,
    float RingRadius = 0f, float RingWidth = 0f)
{
    /// <summary>How far from <see cref="Center"/> it still acts.</summary>
    public float Reach => RingRadius > 0f ? RingRadius + RingWidth : Radius;

    /// <summary>Its weight 0..1 at <paramref name="distance"/> blocks from the center, level with it.</summary>
    public float Weight(float distance)
    {
        if (RingRadius > 0f)
        {
            var t = Math.Clamp(1f - MathF.Abs(distance - RingRadius) / RingWidth, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
        var inside = Math.Clamp(1f - distance * distance / (Radius * Radius), 0f, 1f);
        return inside * inside;
    }

    /// <summary>How far it lifts the surface at <paramref name="point"/> (world x, z).</summary>
    public float HeightAt(Vector2 point) =>
        Heave * Weight(Vector2.Distance(point, new Vector2(Center.X, Center.Z)));
}
