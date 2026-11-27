using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// One Skeleton King block rise (the bone eruption, plans/PROGRESSION.md PR-9), GL-free: one to three lines of burst
/// points every <see cref="MobConfig.SkeletonKingEruptionStepBlocks"/> from <see cref="Origin"/> along each of
/// <see cref="Directions"/>, out to <see cref="MobConfig.SkeletonKingEruptionLengthBlocks"/>. Their heads run together at
/// <see cref="MobConfig.SkeletonKingEruptionSpeed"/>: each point cracks (the telegraph)
/// <see cref="MobConfig.SkeletonKingEruptionTelegraphSeconds"/> before the head reaches it and bursts when it does. Both
/// are handed out once, in order, step by step across the lines. The king's facing at the wind-up, its phase and its
/// attack count decide the lines (<see cref="LineDirections"/>), so a client's mirror runs the same ones for its looks.
/// </summary>
public sealed class BoneEruption(Vector3 origin, IReadOnlyList<Vector3> directions)
{
    private int _cracked;
    private int _burst;
    private float _age;

    /// <summary>A single line along <paramref name="direction"/>.</summary>
    public BoneEruption(Vector3 origin, Vector3 direction) : this(origin, [direction])
    {
    }

    /// <summary>Where the lines start (the king's feet).</summary>
    public Vector3 Origin { get; } = origin;

    /// <summary>The unit horizontal direction of each line.</summary>
    public IReadOnlyList<Vector3> Directions { get; } = directions;

    /// <summary>How many points each line has.</summary>
    public static int PointCount =>
        (int)(MobConfig.SkeletonKingEruptionLengthBlocks / MobConfig.SkeletonKingEruptionStepBlocks);

    /// <summary>How far out along every line the points have burst, in blocks.</summary>
    public float BurstBlocks => _burst * MobConfig.SkeletonKingEruptionStepBlocks;

    /// <summary>Whether every point has burst.</summary>
    public bool Done => _burst >= PointCount;

    /// <summary>Point <paramref name="index"/> (0-based, one step out for the first) of line <paramref name="line"/>.</summary>
    public Vector3 PointAt(int line, int index) =>
        Origin + Directions[line] * ((index + 1) * MobConfig.SkeletonKingEruptionStepBlocks);

    /// <summary>
    /// The lines a rise of <paramref name="lines"/> (clamped to 1..3, the king's phase) runs along from a king facing
    /// <paramref name="forward"/> (a unit ground-plane vector): always one straight at the target, the others
    /// <see cref="MobConfig.SkeletonKingEruptionLineSpreadDegrees"/> to either side of it with open ground between. Two
    /// lines put the second on the side an odd <paramref name="seed"/> (the attack count) names, so a mirror agrees.
    /// </summary>
    public static Vector3[] LineDirections(Vector3 forward, int lines, int seed)
    {
        var spread = MathUtils.ToRadians(MobConfig.SkeletonKingEruptionLineSpreadDegrees);
        return Math.Clamp(lines, 1, 3) switch
        {
            1 => [forward],
            2 => [forward, forward.TurnAboutY((seed & 1) == 0 ? spread : -spread)],
            _ => [forward.TurnAboutY(-spread), forward, forward.TurnAboutY(spread)],
        };
    }

    /// <summary>Ages it by <paramref name="dt"/> and appends the points of every line that cracked and that burst since
    /// the last step.</summary>
    public void Tick(float dt, List<Vector3> cracks, List<Vector3> bursts)
    {
        // The crack runs ahead of the head by the telegraph, so the first points crack at once and burst a beat later
        _age += Math.Max(0f, dt);
        var head = (_age - MobConfig.SkeletonKingEruptionTelegraphSeconds) * MobConfig.SkeletonKingEruptionSpeed;
        var crack = _age * MobConfig.SkeletonKingEruptionSpeed;
        for (; _cracked < PointCount && (_cracked + 1) * MobConfig.SkeletonKingEruptionStepBlocks <= crack; _cracked++)
            AddStep(_cracked, cracks);
        for (; _burst < _cracked && (_burst + 1) * MobConfig.SkeletonKingEruptionStepBlocks <= head; _burst++)
            AddStep(_burst, bursts);
    }

    // Every line's point at one step out
    private void AddStep(int index, List<Vector3> into)
    {
        for (var line = 0; line < Directions.Count; line++)
            into.Add(PointAt(line, index));
    }
}
