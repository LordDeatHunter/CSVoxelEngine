using System.Numerics;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// The Skeleton King attack winding up, as it was aimed when it started (<see cref="SkeletonKing.Windup"/>): what its
/// ground marks are drawn from, here and on a client's mirror alike (both start it from the same attack count).
/// </summary>
/// <param name="Variant">The attack (<see cref="SkeletonKing.SlamVariant"/> and the rest).</param>
/// <param name="Feet">The king's feet when it started.</param>
/// <param name="Forward">The unit ground-plane way it faced then.</param>
/// <param name="Seconds">How long the whole wind-up runs, to its blow.</param>
/// <param name="RiseLines">A rise's line directions; null for any other attack.</param>
public readonly record struct KingWindup(int Variant, Vector3 Feet, Vector3 Forward, float Seconds, Vector3[]? RiseLines);
