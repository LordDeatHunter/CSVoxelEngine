using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>The little geometry the body shapes share: two unit vectors across a direction, and a hash that gives each
/// body its own phase so two of a kind never move in step.</summary>
internal static class ShapeMath
{
    /// <summary>Two unit vectors, square to each other and to the unit <paramref name="along"/>.</summary>
    public static (Vector3 U, Vector3 V) Across(Vector3 along)
    {
        if (along.LengthSquared() < 1e-8f) along = Vector3.UnitZ;
        along = Vector3.Normalize(along);
        var up = MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(along, up));
        return (u, Vector3.Cross(along, u));
    }

    /// <summary>A phase in 0..2pi from a body's id.</summary>
    public static float Phase(int id) => (uint)(id * 2654435761u) % 6283u / 1000f;
}
