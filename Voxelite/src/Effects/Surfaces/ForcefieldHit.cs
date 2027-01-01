using System.Numerics;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// The strike the forcefield shows (<see cref="ForcefieldDissolve"/>): where the beam hit, how far the film round it goes
/// and the seconds since. Film out of reach, another tower's, is left alone.
/// </summary>
public readonly record struct ForcefieldHit(Vector3 At, float Reach, float SinceHit)
{
    /// <summary>No forcefield is struck.</summary>
    public static readonly ForcefieldHit None = new(Vector3.Zero, 1f, -1f);
}
