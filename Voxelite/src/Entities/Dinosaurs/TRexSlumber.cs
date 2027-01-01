using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Core;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// How deep a T-rex sleeps: a gauge of unrest that somebody near fills by how loudly they move (<see cref="Feel"/>) and a noise
/// at once (<see cref="Hear"/>), and that quiet empties. Half full it stirs, an eye open; full, and not before that eye was
/// open for <see cref="TRexConfig.StirWarnSeconds"/>, it is awake, so whoever is careful can back off. GL-free.
/// </summary>
public sealed class TRexSlumber
{
    private float _unrest;
    private float _perSecond;
    private float _stirredFor;

    /// <summary>Whether it stirs, an eye open.</summary>
    public bool IsStirring { get; private set; }

    /// <summary>Sound asleep again.</summary>
    public void Reset()
    {
        _unrest = _perSecond = _stirredFor = 0f;
        IsStirring = false;
    }

    /// <summary>Takes the loudest of <paramref name="targets"/> round the sleeper, <paramref name="distanceTo"/> its nearest
    /// part, as what disturbs it until the next call.</summary>
    public void Feel(IReadOnlyList<IMobTarget> targets, Func<Vector3, float> distanceTo)
    {
        _perSecond = 0f;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead || target.InScene) continue;
            var velocity = target.Velocity;
            var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
            _perSecond = MathF.Max(_perSecond, UnrestOf(speed, target.IsSneaking, distanceTo(target.Eye)));
        }
    }

    /// <summary>The unrest a second somebody moving at <paramref name="speed"/>, <paramref name="distance"/> blocks off,
    /// gives.</summary>
    public static float UnrestOf(float speed, bool sneaking, float distance)
    {
        if (sneaking) return distance <= TRexConfig.SneakRangeBlocks ? TRexConfig.SneakUnrest : 0f;
        if (speed >= TRexConfig.LoudSpeed && distance <= TRexConfig.RunRangeBlocks) return TRexConfig.RunUnrest;
        if (speed >= TRexConfig.StillSpeed && distance <= TRexConfig.WalkRangeBlocks) return TRexConfig.WalkUnrest;
        return distance <= TRexConfig.StillRangeBlocks ? TRexConfig.StillUnrest : 0f;
    }

    /// <summary>A noise that carries <paramref name="radius"/> blocks went off <paramref name="distance"/> away.</summary>
    public void Hear(float distance, float radius)
    {
        if (distance < radius) _unrest += TRexConfig.NoiseUnrest * (1f - 0.6f * distance / radius);
    }

    /// <summary>One frame of its sleep. Returns whether it wakes now.</summary>
    public bool Tick(float deltaTime)
    {
        _unrest = MathUtils.Clamp01(_unrest + (_perSecond > 0f ? _perSecond : -TRexConfig.CalmPerSecond) * deltaTime);
        if (!IsStirring)
        {
            if (_unrest < TRexConfig.StirAt) return false;
            IsStirring = true;
            _stirredFor = 0f;
            return false;
        }

        _stirredFor += deltaTime;
        if (_unrest >= 1f) return _stirredFor >= TRexConfig.StirWarnSeconds;
        if (_unrest < TRexConfig.StirAt * 0.5f) IsStirring = false;
        return false;
    }
}
