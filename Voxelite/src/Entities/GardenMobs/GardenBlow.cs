using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>One blow a <see cref="GardenFight"/> landed, for the manager to bill: who, how hard and of what kind, and
/// where it shoves from and how.</summary>
internal readonly record struct GardenBlow(IMobTarget Target, int Damage, HitKind Kind, Vector3 From, float Speed, float Lift);
