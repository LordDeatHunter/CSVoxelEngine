using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Config;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// One sandworm sand ridge (CB-9), GL-free: from the burrowed head a ridge of churned sand runs along a
/// fixed line at <see cref="SandwormConfig.RidgeSpeed"/> for <see cref="SandwormConfig.RidgeLengthBlocks"/>, a point
/// every <see cref="SandwormConfig.RidgeStepBlocks"/>; each point is marked as the front reaches it and erupts
/// <see cref="SandwormConfig.RidgeDelaySeconds"/> later, so a player who steps off the line in time is spared. The line
/// is fixed when it starts (its start and its yaw), so a client's mirror runs the same ridge from what it is sent.
/// </summary>
public sealed class SandRidge
{
    private readonly Vector3[] _points;
    private float _age;
    private int _marked;
    private int _burst;

    /// <summary>A ridge from <paramref name="start"/> (ground level) along <paramref name="direction"/> on the ground
    /// plane.</summary>
    public SandRidge(Vector3 start, Vector3 direction)
    {
        var flat = new Vector3(direction.X, 0f, direction.Z);
        Direction = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitX;
        var count = Math.Max(1, (int)(SandwormConfig.RidgeLengthBlocks / SandwormConfig.RidgeStepBlocks));
        _points = new Vector3[count];
        for (var i = 0; i < count; i++)
            _points[i] = start + Direction * (SandwormConfig.RidgeStepBlocks * (i + 1));
    }

    /// <summary>Every point of the line, ground level, in order from the head.</summary>
    public IReadOnlyList<Vector3> Points => _points;

    /// <summary>The unit ground direction it runs along.</summary>
    public Vector3 Direction { get; }

    /// <summary>Whether its front has marked every point; the last ones still have to erupt.</summary>
    public bool FrontDone => _marked >= _points.Length;

    /// <summary>Whether every point has erupted.</summary>
    public bool Done => _burst >= _points.Length;

    /// <summary>Ages it by <paramref name="dt"/>, adding the points the front reached this step to
    /// <paramref name="marked"/> and the ones that erupted to <paramref name="bursts"/>.</summary>
    public void Tick(float dt, List<Vector3> marked, List<Vector3> bursts)
    {
        _age += Math.Max(0f, dt);
        var reached = Math.Min(_points.Length,
            (int)(_age * SandwormConfig.RidgeSpeed / SandwormConfig.RidgeStepBlocks) + 1);
        for (; _marked < reached; _marked++) marked.Add(_points[_marked]);
        var erupting = Math.Min(_points.Length,
            (int)(Math.Max(0f, _age - SandwormConfig.RidgeDelaySeconds) * SandwormConfig.RidgeSpeed / SandwormConfig.RidgeStepBlocks)
            + (_age >= SandwormConfig.RidgeDelaySeconds ? 1 : 0));
        for (; _burst < erupting; _burst++) bursts.Add(_points[_burst]);
    }
}
