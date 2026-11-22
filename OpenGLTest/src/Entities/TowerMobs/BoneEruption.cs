using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// One Skeleton King bone eruption (plans/PROGRESSION.md PR-9), GL-free: a line of burst points every
/// <see cref="MobConfig.SkeletonKingEruptionStepBlocks"/> from <see cref="Origin"/> along <see cref="Direction"/>, out to
/// <see cref="MobConfig.SkeletonKingEruptionLengthBlocks"/>. Its head runs at <see cref="MobConfig.SkeletonKingEruptionSpeed"/>:
/// each point cracks (the telegraph) <see cref="MobConfig.SkeletonKingEruptionTelegraphSeconds"/> before the head
/// reaches it and bursts when it does. Both are handed out once, in order. The king's facing at the release and its
/// feet decide it, so a client's mirror runs the same line for its looks.
/// </summary>
public sealed class BoneEruption(Vector3 origin, Vector3 direction)
{
    private int _cracked;
    private int _burst;
    private float _age;

    /// <summary>Where the line starts (the king's feet).</summary>
    public Vector3 Origin { get; } = origin;

    /// <summary>The unit horizontal direction it runs.</summary>
    public Vector3 Direction { get; } = direction;

    /// <summary>How many points the line has.</summary>
    public static int PointCount =>
        (int)(MobConfig.SkeletonKingEruptionLengthBlocks / MobConfig.SkeletonKingEruptionStepBlocks);

    /// <summary>Whether every point has burst.</summary>
    public bool Done => _burst >= PointCount;

    /// <summary>Point <paramref name="index"/> (0-based): one step out for the first.</summary>
    public Vector3 PointAt(int index) => Origin + Direction * ((index + 1) * MobConfig.SkeletonKingEruptionStepBlocks);

    /// <summary>Ages it by <paramref name="dt"/> and appends the points that cracked and that burst since the last step.</summary>
    public void Tick(float dt, List<Vector3> cracks, List<Vector3> bursts)
    {
        // The crack runs ahead of the head by the telegraph, so the first points crack at once and burst a beat later
        _age += Math.Max(0f, dt);
        var head = (_age - MobConfig.SkeletonKingEruptionTelegraphSeconds) * MobConfig.SkeletonKingEruptionSpeed;
        var crack = _age * MobConfig.SkeletonKingEruptionSpeed;
        while (_cracked < PointCount && (_cracked + 1) * MobConfig.SkeletonKingEruptionStepBlocks <= crack)
            cracks.Add(PointAt(_cracked++));
        while (_burst < _cracked && (_burst + 1) * MobConfig.SkeletonKingEruptionStepBlocks <= head)
            bursts.Add(PointAt(_burst++));
    }
}
