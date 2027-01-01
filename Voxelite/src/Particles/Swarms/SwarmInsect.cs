using System;
using System.Numerics;

namespace VoxelEngine.Particles.Swarms;

/// <summary>One insect of a swarm as it is shown (<see cref="SwarmFlock"/>): where it is and how it is turned, and the
/// numbers of its own that keep it from flying like its neighbors.</summary>
internal sealed class SwarmInsect(Vector3 position, Vector3 velocity, float phase)
{
    internal Vector3 Position { get; set; } = position;
    internal Vector3 Velocity { get; set; } = velocity;

    /// <summary>0..1, its own place in every cycle of the swarm.</summary>
    internal float Phase { get; } = phase;

    /// <summary>Which way round it goes.</summary>
    internal float Way { get; } = phase * 7f % 1f < 0.5f ? 1f : -1f;

    /// <summary>Unit vectors: where its head points, and its back.</summary>
    internal Vector3 Forward { get; private set; } = velocity.NormalizeSafeOr(Vector3.UnitZ);
    internal Vector3 Up { get; private set; } = Vector3.UnitY;

    private float _age;
    private float _going;

    /// <summary>Whether its swarm no longer counts it: it is on its way out.</summary>
    internal bool IsGoing { get; private set; }

    internal bool IsGone => _going >= SwarmConfig.InsectGoSeconds;

    /// <summary>The share of its full size it is shown at, as it comes and as it goes.</summary>
    internal float Size => MathUtils.Clamp01(_age / SwarmConfig.InsectComeSeconds)
                           * (1f - MathUtils.Clamp01(_going / SwarmConfig.InsectGoSeconds));

    internal void Go() => IsGoing = true;

    /// <summary>Moves it on, turning its head along its path and its back toward <paramref name="up"/>.</summary>
    internal void Advance(float deltaTime, Vector3 up)
    {
        _age += deltaTime;
        if (IsGoing) _going += deltaTime;
        Position += Velocity * deltaTime;
        var turn = MathF.Min(1f, 12f * deltaTime);
        Up = Vector3.Lerp(Up, up, turn).NormalizeSafeOr(Vector3.UnitY);
        // A crawling or hovering insect keeps its heading; the head never points along the back
        var heading = Velocity.LengthSquared() > 0.04f ? Vector3.Lerp(Forward, Vector3.Normalize(Velocity), turn) : Forward;
        heading -= Up * (Vector3.Dot(heading, Up) * 0.6f);
        Forward = heading.NormalizeSafeOr(Forward);
    }

    /// <summary>The matrix that sets a model facing -Z, its feet at the origin, where the insect is, at
    /// <paramref name="scale"/>.</summary>
    internal Matrix4x4 Model(float scale)
    {
        var right = Vector3.Cross(Forward, Up).NormalizeSafeOr(Vector3.UnitX) * scale;
        var up = Vector3.Cross(right, Forward);
        var back = -Forward * scale;
        return new Matrix4x4(right.X, right.Y, right.Z, 0f, up.X, up.Y, up.Z, 0f, back.X, back.Y, back.Z, 0f,
            Position.X, Position.Y, Position.Z, 1f);
    }
}
