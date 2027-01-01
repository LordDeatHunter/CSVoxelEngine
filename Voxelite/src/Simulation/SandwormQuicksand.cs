using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation;

/// <summary>
/// The pools a sandworm left (GL-free): quicksand from its globs, which lies there for
/// <see cref="SandwormConfig.QuicksandSeconds"/> and keeps slowing every target that stands in it, and venom
/// (<see cref="SandwormStandConfig.PoolSeconds"/>), which keeps poisoning them. The authoritative side makes and ages them;
/// a client's copy is what the server last sent (<see cref="Mirror"/>), aged between snapshots. Main thread only.
/// </summary>
internal sealed class SandwormQuicksand
{
    /// <summary>What the worm's wet sand does to whoever it clings to.</summary>
    internal const string SlowEffect = "slowness";

    private readonly List<QuicksandPool> _pools = [];
    private float _untilTick;
    private float _untilPoison;

    /// <summary>The pools there are.</summary>
    public IReadOnlyList<QuicksandPool> Pools => _pools;

    /// <summary>A glob landed at <paramref name="center"/> (ground level); the oldest pool of quicksand goes when there are too
    /// many.</summary>
    public void Add(Vector3 center) =>
        Add(new QuicksandPool(center, SandwormConfig.QuicksandSeconds), SandwormConfig.QuicksandPools);

    /// <summary>Venom landed at <paramref name="center"/> (ground level): a pool of its own, or more of the one it fell
    /// into.</summary>
    public void AddVenom(Vector3 center)
    {
        for (var i = 0; i < _pools.Count; i++)
        {
            if (_pools[i].Kind != SandwormPoolKind.Venom
                || Vector3.Distance(_pools[i].Center, center) >= SandwormStandConfig.PoolApartBlocks) continue;
            _pools[i] = _pools[i] with { Left = SandwormStandConfig.PoolSeconds };
            return;
        }
        Add(new QuicksandPool(center, SandwormStandConfig.PoolSeconds, SandwormPoolKind.Venom), SandwormStandConfig.Pools);
    }

    private void Add(QuicksandPool pool, int most)
    {
        var count = 0;
        foreach (var other in _pools)
            if (other.Kind == pool.Kind) count++;
        if (count >= most) _pools.RemoveAt(_pools.FindIndex(other => other.Kind == pool.Kind));
        _pools.Add(pool);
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

    /// <summary>Slows every one of <paramref name="targets"/> on the ground in quicksand, and poisons the ones in
    /// venom.</summary>
    public void Drag(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        _untilTick -= deltaTime;
        _untilPoison -= deltaTime;
        if (_pools.Count == 0) return;
        if (_untilTick <= 0f)
        {
            _untilTick = SandwormConfig.QuicksandTickSeconds;
            Touch(targets, SandwormPoolKind.Quicksand, SandwormConfig.QuicksandHeight, SlowEffect, SandwormConfig.QuicksandSlowScale);
        }
        if (_untilPoison > 0f) return;
        _untilPoison = SandwormStandConfig.PoolTickSeconds;
        Touch(targets, SandwormPoolKind.Venom, SandwormStandConfig.PoolHeight, SandwormStandBlows.PoisonEffect,
            SandwormStandConfig.PoolPoisonScale);
    }

    private void Touch(IReadOnlyList<IMobTarget> targets, SandwormPoolKind kind, float height, string effect, float scale)
    {
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || target.IsDead || !target.IsGrounded) continue;
            for (var i = 0; i < _pools.Count; i++)
            {
                if (_pools[i].Kind != kind || !MobTargets.InShockwave(_pools[i].Center, target.Eye, _pools[i].Radius, height)) continue;
                StatusEffects.Apply(target, effect, scale);
                break;
            }
        }
    }
}
