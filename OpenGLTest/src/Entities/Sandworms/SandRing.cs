using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Config;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// One sandworm encircle's closing ring of eruptions (plans/COMBAT.md CB-13), GL-free: round a fixed center,
/// <see cref="SandwormConfig.RingSteps"/> rings shrinking from <see cref="SandwormConfig.RingStartRadius"/> to
/// <see cref="SandwormConfig.RingEndRadius"/>, one every <see cref="SandwormConfig.RingStepSeconds"/>, each of
/// <see cref="SandwormConfig.RingPoints"/> points evenly round it less the ones within half of
/// <see cref="SandwormConfig.RingGapDegrees"/> of the gap's yaw, so every ring leaves the same way out. A ring's points
/// are marked when it starts and erupt <see cref="SandwormConfig.RingDelaySeconds"/> later. The center and the gap are
/// fixed when it starts, so a client's mirror runs the same ring from what it is sent (the worm's surfacing point and
/// heading). Yaws follow the worm's heading: (sin, cos) = (X, Z).
/// </summary>
public sealed class SandRing
{
    private readonly Vector3[][] _rings;
    private float _age;
    private int _marked;
    private int _burst;

    /// <summary>A ring round <paramref name="center"/> (ground level) whose gap faces yaw <paramref name="gapYaw"/>
    /// (radians).</summary>
    public SandRing(Vector3 center, float gapYaw)
    {
        Center = center;
        GapYaw = gapYaw;
        var steps = Math.Max(1, SandwormConfig.RingSteps);
        _rings = new Vector3[steps][];
        var points = new List<Vector3>(SandwormConfig.RingPoints);
        for (var step = 0; step < steps; step++)
        {
            var radius = steps == 1
                ? SandwormConfig.RingStartRadius
                : MathUtils.Lerp(SandwormConfig.RingStartRadius, SandwormConfig.RingEndRadius, step / (float)(steps - 1));
            points.Clear();
            for (var i = 0; i < SandwormConfig.RingPoints; i++)
            {
                var yaw = gapYaw + MathF.Tau * (i + 0.5f) / SandwormConfig.RingPoints;
                if (InGap(yaw, gapYaw)) continue;
                points.Add(center + new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * radius);
            }
            _rings[step] = points.ToArray();
        }
    }

    /// <summary>The fixed center, ground level.</summary>
    public Vector3 Center { get; }

    /// <summary>The yaw (radians) the gap faces from the center.</summary>
    public float GapYaw { get; }

    /// <summary>The points of ring <paramref name="step"/> (0 the widest), ground level.</summary>
    public IReadOnlyList<Vector3> RingAt(int step) => _rings[step];

    /// <summary>How many rings close in.</summary>
    public int Steps => _rings.Length;

    /// <summary>Whether every ring has erupted.</summary>
    public bool Done => _burst >= _rings.Length;

    /// <summary>Whether a point at yaw <paramref name="yaw"/> from the center lies in the gap facing
    /// <paramref name="gapYaw"/>.</summary>
    public static bool InGap(float yaw, float gapYaw)
    {
        var delta = yaw - gapYaw;
        delta -= MathF.Round(delta / MathF.Tau) * MathF.Tau;
        return MathF.Abs(delta) <= SandwormConfig.RingGapDegrees * 0.5f * (MathF.PI / 180f);
    }

    /// <summary>Ages it by <paramref name="dt"/>, adding the points of the rings that started this step to
    /// <paramref name="marked"/> and of the ones that erupted to <paramref name="bursts"/>.</summary>
    public void Tick(float dt, List<Vector3> marked, List<Vector3> bursts)
    {
        _age += Math.Max(0f, dt);
        var started = Math.Min(_rings.Length, (int)(_age / SandwormConfig.RingStepSeconds) + 1);
        for (; _marked < started; _marked++) marked.AddRange(_rings[_marked]);
        var due = _age - SandwormConfig.RingDelaySeconds;
        var erupted = due < 0f ? 0 : Math.Min(_rings.Length, (int)(due / SandwormConfig.RingStepSeconds) + 1);
        for (; _burst < erupted; _burst++) bursts.AddRange(_rings[_burst]);
    }
}
