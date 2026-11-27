using System;
using System.Numerics;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// One Skeleton King bone cage (plans/COMBAT.md CB-8), GL-free: <see cref="MobConfig.SkeletonKingCagePoints"/> spots
/// evenly round a ring of <see cref="MobConfig.SkeletonKingCageRadius"/> about <see cref="Center"/>, a run of
/// <see cref="MobConfig.SkeletonKingCageGapPoints"/> of them left out as the way out, marked for
/// <see cref="MobConfig.SkeletonKingCageDelaySeconds"/> and then bursting. The gap comes from the king's attack count (a
/// seed both the server and a client's mirror know), so the mirror marks the same ring.
/// </summary>
public sealed class BoneCage
{
    private float _age;
    private bool _burst;

    /// <summary>A cage about <paramref name="center"/> (feet level) whose gap a <paramref name="seed"/> places.</summary>
    public BoneCage(Vector3 center, int seed)
    {
        Center = center;
        var slots = MobConfig.SkeletonKingCagePoints;
        var gap = Math.Clamp(MobConfig.SkeletonKingCageGapPoints, 1, slots - 1);
        var gapStart = new Random(seed).Next(slots);
        Points = new Vector3[slots - gap];
        var n = 0;
        for (var i = 0; i < slots; i++)
        {
            // The slots from gapStart on, wrapping round, stay open
            if ((i - gapStart + slots) % slots < gap) continue;
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / slots);
            Points[n++] = center + new Vector3(cos * MobConfig.SkeletonKingCageRadius, 0f, sin * MobConfig.SkeletonKingCageRadius);
        }
    }

    /// <summary>The ring's center, at feet level.</summary>
    public Vector3 Center { get; }

    /// <summary>The spots that burst (every slot of the ring but the gap's), at feet level.</summary>
    public Vector3[] Points { get; }

    /// <summary>How far the marking is, 0..1 (1 when the spots burst).</summary>
    public float Marking01 => Math.Clamp(_age / MobConfig.SkeletonKingCageDelaySeconds, 0f, 1f);

    /// <summary>Whether it has burst.</summary>
    public bool Done => _burst;

    /// <summary>Ages it by <paramref name="dt"/>; true once, on the step its spots burst.</summary>
    public bool Tick(float dt)
    {
        _age += Math.Max(0f, dt);
        if (_burst || _age < MobConfig.SkeletonKingCageDelaySeconds) return false;
        _burst = true;
        return true;
    }
}
