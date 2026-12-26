using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation;

/// <summary>
/// The pools of quicksand a sandworm's globs left (GL-free): each lies there for <see cref="SandwormConfig.QuicksandSeconds"/>
/// and keeps slowing every target that stands in it. The authoritative side makes and ages them; a client's copy is what
/// the server last sent (<see cref="Mirror"/>), aged between snapshots. Main thread only.
/// </summary>
internal sealed class SandwormQuicksand
{
    /// <summary>What the worm's wet sand does to whoever it clings to.</summary>
    internal const string SlowEffect = "slowness";

    private readonly List<QuicksandPool> _pools = [];
    private float _untilTick;

    /// <summary>The pools there are.</summary>
    public IReadOnlyList<QuicksandPool> Pools => _pools;

    /// <summary>A glob landed at <paramref name="center"/> (ground level); the oldest pool goes when there are too
    /// many.</summary>
    public void Add(Vector3 center)
    {
        if (_pools.Count >= SandwormConfig.QuicksandPools) _pools.RemoveAt(0);
        _pools.Add(new QuicksandPool(center, SandwormConfig.QuicksandSeconds));
    }

    /// <summary>Replaces the pools with the server's.</summary>
    public void Mirror(IReadOnlyList<QuicksandPool> pools)
    {
        _pools.Clear();
        _pools.AddRange(pools);
    }

    /// <summary>Ages the pools.</summary>
    public void Age(float deltaTime)
    {
        for (var i = _pools.Count - 1; i >= 0; i--)
        {
            _pools[i] = _pools[i] with { Left = _pools[i].Left - deltaTime };
            if (_pools[i].Left <= 0f) _pools.RemoveAt(i);
        }
    }

    /// <summary>Slows every one of <paramref name="targets"/> on the ground in a pool.</summary>
    public void Drag(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        _untilTick -= deltaTime;
        if (_untilTick > 0f || _pools.Count == 0) return;
        _untilTick = SandwormConfig.QuicksandTickSeconds;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || target.IsDead || !target.IsGrounded) continue;
            for (var i = 0; i < _pools.Count; i++)
            {
                if (!MobTargets.InShockwave(_pools[i].Center, target.Eye, SandwormConfig.QuicksandRadius, SandwormConfig.QuicksandHeight))
                    continue;
                StatusEffects.Apply(target, SlowEffect, SandwormConfig.QuicksandSlowScale);
                break;
            }
        }
    }
}
