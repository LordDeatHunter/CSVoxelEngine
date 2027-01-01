using System;
using System.Numerics;

namespace VoxelEngine.Commands;

/// <summary>Which mobs a command picks: those of <see cref="Kind"/> (any kind when null) within <see cref="Radius"/>
/// blocks of <see cref="Center"/> (anywhere when infinite).</summary>
public readonly record struct MobSelector(string? Kind, Vector3 Center, float Radius)
{
    /// <summary>Every mob of every kind, wherever it is.</summary>
    public static MobSelector All => new(null, Vector3.Zero, float.PositiveInfinity);

    /// <summary>Whether a mob of entity kind <paramref name="kind"/> standing at <paramref name="position"/> is
    /// picked.</summary>
    public bool Matches(string kind, Vector3 position) =>
        (Kind == null || string.Equals(Kind, kind, StringComparison.OrdinalIgnoreCase))
        && Vector3.DistanceSquared(Center, position) <= Radius * Radius;
}
