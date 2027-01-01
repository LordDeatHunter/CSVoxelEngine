using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation;

/// <summary>
/// What the standing sandworm does to its targets (<see cref="Entities.Sandworms.Moves.StandMove"/>), on the authoritative
/// side: it flies the venom of the spew and of the long lob, which poisons and leaves pools (<see cref="SandwormQuicksand"/>),
/// throws the scarabs it retches (<see cref="ScarabBrood"/>) and brings the bow down on everybody along its strip. Main thread
/// only.
/// </summary>
internal sealed class SandwormStandBlows(SandwormQuicksand pools, ScarabBrood brood)
{
    /// <summary>What the worm's venom does.</summary>
    internal const string PoisonEffect = "poison";

    // The stream's gobs and the lob's globs, apart because a glob bursts
    private readonly MobMissiles _gobs = new();
    private readonly MobMissiles _globs = new();
    private readonly List<VenomShot> _shots = [];
    private readonly List<Vector3> _scarabs = [];
    // Seconds until the stream may hurt a target again
    private readonly Dictionary<IMobTarget, float> _spared = [];
    private readonly ushort _venomId = ContentRegistry.RequireItem("venom_gob").Id;

    /// <summary>The gobs of the stream in flight.</summary>
    public IReadOnlyList<ThrownProjectile> Gobs => _gobs.Flying;

    /// <summary>The globs of the long lob in flight.</summary>
    public IReadOnlyList<ThrownProjectile> Globs => _globs.Flying;

    /// <summary>Lets out what <paramref name="worm"/> has due this frame; returns the damage its bow dealt.</summary>
    public int Strike(Sandworm worm, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        var lips = worm.Position + SandwormPose.Direction(worm.Chain, 0) * SandwormConfig.HeadReachBlocks;
        _shots.Clear();
        worm.Brain.TakeVenom(_shots);
        foreach (var shot in _shots)
            (shot.Burst ? _globs : _gobs).Launch(_venomId, lips, BodyMotion.Lob(shot.Spot - lips, shot.Seconds),
                shot.Burst ? 0 : SandwormStandConfig.SpewDamage);
        _scarabs.Clear();
        worm.Brain.TakeBrood(_scarabs);
        foreach (var spot in _scarabs) brood.Retch(lips, spot, chunks);
        return worm.Brain.TakeBow() ? Bow(worm, targets) : 0;
    }

    /// <summary>Flies the venom one frame; returns the damage it dealt.</summary>
    public int Fly(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, string? name)
    {
        var dealt = 0;
        foreach (var target in new List<IMobTarget>(_spared.Keys))
            if ((_spared[target] -= deltaTime) <= 0f) _spared.Remove(target);

        _gobs.Update(deltaTime, chunks, targets);
        foreach (var hit in _gobs.Hits)
        {
            if (!_spared.TryAdd(hit.Target, SandwormStandConfig.SpewHitSeconds)) continue;
            if (!hit.Target.TakeHit(hit.Damage, HitKind.Projectile, Vector3.Zero, 0f, 0f, name)) continue;
            dealt += hit.Damage;
            StatusEffects.Apply(hit.Target, PoisonEffect, SandwormStandConfig.SpewPoisonScale);
        }
        foreach (var landing in _gobs.Landings) pools.AddVenom(OnSand(chunks, landing));

        _globs.Update(deltaTime, chunks, targets);
        foreach (var landing in _globs.Landings) dealt += Burst(chunks, landing, targets, name);
        foreach (var hit in _globs.Hits) dealt += Burst(chunks, hit.Target.Eye, targets, name);
        return dealt;
    }

    private static Vector3 OnSand(ChunkManager chunks, Vector3 at) => at with { Y = SandwormGround.At(chunks, at.X, at.Z).SurfaceY };

    // A glob comes apart over everybody near it and leaves its pool
    private int Burst(ChunkManager chunks, Vector3 at, IReadOnlyList<IMobTarget> targets, string? name)
    {
        var center = OnSand(chunks, at);
        pools.AddVenom(center);
        var dealt = 0;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead
                || !MobTargets.InShockwave(center, target.Eye, SandwormStandConfig.LobRadius, SandwormStandConfig.LobHeight))
                continue;
            if (!target.TakeHit(SandwormStandConfig.LobDamage, HitKind.Projectile, Away(center, target.Eye), 2f, 0f, name)) continue;
            dealt += SandwormStandConfig.LobDamage;
            StatusEffects.Apply(target, PoisonEffect, SandwormStandConfig.LobPoisonScale);
        }
        return dealt;
    }

    // The whole length of it comes down: everybody on the strip is hit once and thrown off it sideways
    private static int Bow(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        var root = worm.Brain.SurfacePoint;
        var ahead = new Vector3(MathF.Sin(worm.Brain.SurfaceYaw), 0f, MathF.Cos(worm.Brain.SurfaceYaw));
        var side = new Vector3(ahead.Z, 0f, -ahead.X);
        var dealt = 0;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead) continue;
            var along = Vector3.Dot(target.Eye - root, ahead);
            var across = Vector3.Dot(target.Eye - root, side);
            // The nearest point of its line, and the shockwave's own test of what stands by it
            var line = root + ahead * Math.Clamp(along, 0f, SandwormStandConfig.BowLength);
            if (!MobTargets.InShockwave(line, target.Eye, SandwormStandConfig.BowHalfWidth, SandwormStandConfig.BowHeight)) continue;
            if (target.TakeHit(SandwormStandConfig.BowDamage, HitKind.Heavy, side * (across < 0f ? -1f : 1f),
                    SandwormStandConfig.BowKnockback, 0f, worm.Type.DisplayName))
                dealt += SandwormStandConfig.BowDamage;
        }
        return dealt;
    }

    private static Vector3 Away(Vector3 from, Vector3 eye)
    {
        var away = new Vector3(eye.X - from.X, 0f, eye.Z - from.Z);
        return away.LengthSquared() < 0.01f ? Vector3.UnitX : Vector3.Normalize(away);
    }
}
