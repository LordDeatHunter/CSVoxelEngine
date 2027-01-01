using System.Numerics;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>One blow a <see cref="MagmaFight"/> landed, for the cave manager to bill: who, how hard and of what kind,
/// where it shoves from and how, and the share of <c>burning</c> a landed one leaves (0 for none).</summary>
internal readonly record struct MagmaBlow(IMobTarget Target, int Damage, HitKind Kind, Vector3 From, float Speed,
    float Lift, float Burn);
