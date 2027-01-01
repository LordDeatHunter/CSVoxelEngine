using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Particles;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation;

/// <summary>
/// Owns the sandworm boss (plans/SANDWORM.md): at most one living at a time, never spawned by a ring (it is
/// summoned, or placed by a scenario or a save restore). Each frame it picks the nearest target within reach (a
/// non-immune one first) and keeps digging toward where it last saw one for a moment after losing it, lets the
/// worm hunt it over the sand under the chain, bills the head's chomp and the dash's contact to every target they
/// touch, rolls the loot on a kill and retires a worm whose head has strayed from the desert or whose targets are
/// all far. It also lobs the worm's sand spit (<see cref="Spits"/>: damage and slowness on a hit), sends its dive
/// shockwave out over the sand (a target in the air is spared), brings the giant scarabs it calls
/// (<see cref="ScarabBrood"/>), bills what it does while it stands (<see cref="SandwormStandBlows"/>), flies its globs
/// and lays the quicksand they leave (<see cref="SandwormQuicksand"/>) and enrages it under <see cref="SandwormConfig.EnrageShare"/> of its health (PR-10). Joins the world's
/// <see cref="MobCaps"/>. Main thread only.
/// </summary>
public sealed class SandwormManager : IMobPopulation
{
    private readonly EntityType? _type;
    private readonly MobCaps _caps;
    private readonly List<Sandworm> _worms = [];
    private readonly List<ushort> _loot = [];
    private readonly Dictionary<Sandworm, (Vector3 Point, float Age)> _lastTargets = [];
    // The sand blasts the worms spat, in flight
    private readonly MobMissiles _spits = new();
    // The globs of quicksand it heaved, in flight, the spots heaved at this frame and the pools they left
    private readonly MobMissiles _globs = new();
    private readonly List<Vector3> _globSpots = [];
    private readonly SandwormQuicksand _quicksand = new();
    private readonly ScarabBrood _brood = new();
    private readonly SandwormStandBlows _stand;
    private readonly ushort _sandId = ContentRegistry.RequireBlock("sand").Id;

    /// <summary>The sand blasts in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Spits => _spits.Flying;

    /// <summary>The globs of quicksand in flight, likewise.</summary>
    public IReadOnlyList<ThrownProjectile> Globs => _globs.Flying;

    /// <summary>The venom of a standing worm in flight, likewise: its stream's and its long lob's.</summary>
    public IReadOnlyList<ThrownProjectile> VenomGobs => _stand.Gobs;
    public IReadOnlyList<ThrownProjectile> VenomGlobs => _stand.Globs;

    /// <summary>The pools of quicksand and venom lying about.</summary>
    public IReadOnlyList<QuicksandPool> Quicksand => _quicksand.Pools;

    /// <summary>Puts a scarab the worm called into the world (<see cref="ScarabBrood.Summon"/>).</summary>
    internal Func<Vector3, GiantScarab?>? SummonScarab { init => _brood.Summon = value; }

    /// <summary>A client takes the server's pools.</summary>
    internal void MirrorQuicksand(IReadOnlyList<QuicksandPool> pools) => _quicksand.Mirror(pools);

    /// <summary>Joins <paramref name="caps"/> (the world's), or caps itself alone when none is given (tests).
    /// <paramref name="type"/> may be null (unregistered content), which leaves the boss out.</summary>
    public SandwormManager(EntityType? type, MobCaps? caps = null)
    {
        _type = type;
        _stand = new SandwormStandBlows(_quicksand, _brood);
        _caps = caps ?? new MobCaps();
        _caps.Register(this);
    }

    /// <summary>Whether the players who strike its worms see them late, as a server's do (<see cref="SandwormTrail"/>).</summary>
    public bool ServesClients { get; init; }

    /// <summary>Every worm still drawn: the living one plus any playing its death.</summary>
    public IReadOnlyList<Sandworm> Worms => _worms;

    /// <summary>Worms that are alive (not yet dying), what the global caps count.</summary>
    public int LivingCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _worms.Count; i++)
                if (!_worms[i].IsDying) count++;
            return count;
        }
    }

    /// <summary>Health the worm took off every target together during the most recent update; each hit also
    /// reached its target through <see cref="IMobTarget.TakeHit"/>.</summary>
    public int DamageDealtThisFrame { get; private set; }

    /// <summary>
    /// Puts a worm with its head at <paramref name="head"/> (under the sand for a summon), unless one is alive
    /// already, the content is unregistered or the hard mob cap is full: a forced spawn that may pass the natural
    /// cap. Null when refused.
    /// </summary>
    public Sandworm? Spawn(Vector3 head, float heading = 0f)
    {
        if (_type == null || LivingCount > 0 || _caps.ForcedRoom <= 0) return null;
        var worm = new Sandworm(_type, head, heading);
        if (ServesClients) worm.KeepTrail();
        _worms.Add(worm);
        return worm;
    }

    /// <summary>A client mirror of the server worm first seen with its head at <paramref name="head"/> facing
    /// <paramref name="facing"/> (radians): display-only, never judged against the one-alive rule, its chain laid
    /// out behind it. Null for unregistered content or a full hard cap.</summary>
    public Sandworm? SpawnMirror(Vector3 head, float facing)
    {
        if (_type == null || _caps.ForcedRoom <= 0) return null;
        var worm = new Sandworm(_type, head, facing);
        worm.MarkMirror();
        _worms.Add(worm);
        return worm;
    }

    /// <summary>Whether a worm is alive (the summon item refuses a second).</summary>
    public bool HasLiving => LivingCount > 0;

    /// <summary>
    /// Whether a dragonfly wing may wake a worm from the cell (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>): none alive, room under the hard cap, the cell loaded, its column desert whatever block is
    /// there, and no more than <see cref="SandwormConfig.SummonDepthBlocks"/> under the land, so a wing is not spent in a cave.
    /// </summary>
    public bool CanSummonAt(ChunkManager chunks, int x, int y, int z) =>
        _type != null && !HasLiving && _caps.ForcedRoom > 0
        && chunks.TryGetCell(x, y, z, out _, out _) && SandwormGround.IsDesert(chunks, x + 0.5f, z + 0.5f)
        && y >= SandwormGround.At(chunks, x + 0.5f, z + 0.5f).SurfaceY - SandwormConfig.SummonDepthBlocks;

    /// <summary>Wakes a worm under the land of that column when <see cref="CanSummonAt"/> allows; it begins in its
    /// thump. Null when refused.</summary>
    public Sandworm? Summon(ChunkManager chunks, int x, int y, int z)
    {
        if (!CanSummonAt(chunks, x, y, z)) return null;
        var surface = SandwormGround.At(chunks, x + 0.5f, z + 0.5f).SurfaceY;
        return Spawn(new Vector3(x + 0.5f, surface - SandwormConfig.BurrowDepthBlocks, z + 0.5f));
    }

    /// <summary>A client's network reconcile: the server no longer reports this worm, so it plays its death.</summary>
    public bool Remove(Sandworm worm)
    {
        if (!_worms.Contains(worm)) return false;
        worm.BeginDying();
        return true;
    }

    /// <summary>Advances every client mirror (a client never ticks the AI): the head dead-reckons along the
    /// server's velocity and the chain follows, over the sand of <paramref name="chunks"/>; a mirror whose death
    /// has played is dropped.</summary>
    public void AnimateMirrors(float deltaTime, ChunkManager chunks)
    {
        for (var i = _worms.Count - 1; i >= 0; i--)
        {
            _worms[i].AnimateMirrorFrame(deltaTime, (x, z) => SandwormGround.At(chunks, x, z));
            if (!_worms[i].IsRemovable) continue;
            _lastTargets.Remove(_worms[i]);
            _worms.RemoveAt(i);
        }
        _quicksand.Age(deltaTime);
    }

    /// <summary>The frame: hunts, bites, loots and retires.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, IReadOnlyList<IMobTarget> targets,
        BlockDebrisSystem? debris = null)
    {
        DamageDealtThisFrame = 0;
        if (chunks == null || targets == null) return;
        for (var i = _worms.Count - 1; i >= 0; i--)
        {
            var worm = _worms[i];
            UpdateWorm(worm, deltaTime, chunks, targets);
            worm.UpdateHazards(deltaTime, chunks);

            if (worm.IsDying)
            {
                if (worm.IsRemovable)
                {
                    _lastTargets.Remove(worm);
                    _worms.RemoveAt(i);
                }

                continue;
            }

            if (worm.IsDead)
            {
                DropLoot(worm, chunks, drops);
                worm.BeginDying();
                continue;
            }

            if (worm.Brain.IsFinished)
            {
                // It sank away for good: gone without loot
                worm.BeginDying();
                _lastTargets.Remove(worm);
                _worms.RemoveAt(i);
                continue;
            }

            Bite(worm, targets);
            Spit(worm, targets);
            DiveShock(worm, targets);
            TailSlam(worm, targets);
            if (worm.Brain.TakeCall()) _brood.Call(worm.SurfacePoint, worm.SurfaceYaw, chunks);
            HeaveGlobs(worm);
            DamageDealtThisFrame += _stand.Strike(worm, chunks, targets);
        }

        // The worm dead or gone, its brood goes too
        if (!HasLiving) _brood.Dismiss();
        FlyGlobs(deltaTime, chunks, targets);
        DamageDealtThisFrame += _stand.Fly(deltaTime, chunks, targets, _type?.DisplayName);
        _spits.Update(deltaTime, chunks, targets);
        var hits = _spits.Hits;
        for (var i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            if (!hit.Target.TakeHit(hit.Damage, HitKind.Projectile, Vector3.Zero, 0f, 0f, _type?.DisplayName)) continue;
            DamageDealtThisFrame += hit.Damage;
            StatusEffects.Apply(hit.Target, SandwormQuicksand.SlowEffect, SandwormConfig.SpitSlowScale);
        }
    }

    // Each glob drawn as sand from the mouth to the spot it is meant for
    private void HeaveGlobs(Sandworm worm)
    {
        _globSpots.Clear();
        worm.Brain.TakeGlobs(_globSpots);
        var mouth = worm.Position + new Vector3(0f, SandwormConfig.HeadRadiusBlocks * 0.5f, 0f);
        foreach (var spot in _globSpots)
        {
            var seconds = MathF.Max(SandwormConfig.QuicksandMinFlightSeconds,
                Vector3.Distance(mouth, spot) / SandwormConfig.QuicksandGlobSpeed);
            _globs.Launch(_sandId, mouth, BodyMotion.Lob(spot - mouth, seconds), damage: 0);
        }
    }

    // A glob hurts nobody: it leaves its pool where it comes down, or at the feet of whoever it bursts on
    private void FlyGlobs(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _globs.Update(deltaTime, chunks, targets);
        foreach (var landing in _globs.Landings) Pool(chunks, landing);
        foreach (var hit in _globs.Hits) Pool(chunks, hit.Target.Eye);
        _quicksand.Age(deltaTime);
        _quicksand.Drag(deltaTime, targets);
    }

    private void Pool(ChunkManager chunks, Vector3 at) =>
        _quicksand.Add(at with { Y = SandwormGround.At(chunks, at.X, at.Z).SurfaceY });

    // Which blast of an enraged spit's fan comes next
    private int _spitFan;

    // The ridge or ring each target was last thrown by, so one ridge or one ring throws a target once
    private readonly Dictionary<IMobTarget, object> _eruptionStruck = new();

    // Every ridge or ring point that erupted this step throws up each target near it, once per ridge or ring
    private void BillEruptions(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        var bursts = worm.Brain.SandBursts;
        if (bursts.Count == 0 || worm.Brain.Eruption is not { } eruption) return;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || target.IsDead) continue;
            if (_eruptionStruck.TryGetValue(target, out var last) && ReferenceEquals(last, eruption.Source)) continue;
            foreach (var point in bursts)
            {
                if (!MobTargets.InShockwave(point, target.Eye, eruption.Radius, eruption.Height)) continue;
                _eruptionStruck[target] = eruption.Source;
                if (target.TakeHit(eruption.Damage, HitKind.Area, AwayFrom(point, target), 3f, eruption.Lift, worm.Type.DisplayName))
                    DamageDealtThisFrame += eruption.Damage;
                break;
            }
        }
    }

    // The unit ground direction from point out to target (any way when it stands right on it)
    private static Vector3 AwayFrom(Vector3 point, IMobTarget target)
    {
        var away = new Vector3(target.Eye.X - point.X, 0f, target.Eye.Z - point.Z);
        return away.LengthSquared() < 0.01f ? Vector3.UnitX : Vector3.Normalize(away);
    }

    // The tail came down: every target near the point takes a heavy blow, which only a raised shield turns
    private void TailSlam(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        if (!worm.Brain.TakeTailSlam(out var point)) return;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead
                || !MobTargets.InShockwave(point, target.Eye, SandwormConfig.TailSlamRadius, SandwormConfig.TailSlamHeight))
                continue;
            if (target.TakeHit(SandwormConfig.TailSlamDamage, HitKind.Heavy, AwayFrom(point, target),
                    SandwormConfig.TailSlamKnockback, 0f, worm.Type.DisplayName))
                DamageDealtThisFrame += SandwormConfig.TailSlamDamage;
        }
    }

    // The spit phase's blasts due this frame, lobbed at the target the worm hunts
    private void Spit(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        var due = worm.Brain.TakeSpit();
        if (due <= 0 || PickBody(worm, targets) is not { } body || PickTarget(worm, targets) is not { } chest) return;
        var mouth = worm.Position + new Vector3(0f, SandwormConfig.HeadRadiusBlocks * 0.5f, 0f);
        // Led at where the target will be when the blast lands; an enraged worm fans its blasts out round that point
        var aim = SandwormBrain.Lead(chest, body.Velocity, Vector3.Distance(mouth, chest) / SandwormConfig.SpitSpeed);
        for (var i = 0; i < due; i++)
        {
            GoblinAim.TryLaunchVelocity(mouth, aim, SandwormConfig.SpitSpeed, ThrownProjectile.Gravity, out var velocity);
            if (worm.Brain.Enraged)
            {
                _spitFan = (_spitFan + 1) % SandwormConfig.SpitBlastsEnraged;
                var offset = (_spitFan - (SandwormConfig.SpitBlastsEnraged - 1) * 0.5f) * SandwormConfig.SpitSpreadDegrees;
                velocity = GoblinAim.ScatterVelocity(velocity, MathUtils.ToRadians(offset), 0f, 1f);
            }
            _spits.Launch(_sandId, mouth, velocity, SandwormConfig.SpitDamage);
        }
    }

    // A dive went back under: every target on the ground near that point is thrown out; one in the air is spared
    private void DiveShock(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        if (!worm.Brain.TakeDiveImpact(out var point)) return;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead || !target.IsGrounded
                || !MobTargets.InShockwave(point, target.Eye, SandwormConfig.DiveShockRadius, SandwormConfig.DiveShockHeight))
                continue;
            if (target.TakeHit(SandwormConfig.DiveShockDamage, HitKind.Area, AwayFrom(point, target),
                    SandwormConfig.DiveShockKnockback, 0f, worm.Type.DisplayName))
                DamageDealtThisFrame += SandwormConfig.DiveShockDamage;
        }
    }

    private void UpdateWorm(Sandworm worm, float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        var seen = PickTarget(worm, targets);
        if (seen is { } point)
            _lastTargets[worm] = (point, 0f);
        var target = seen ?? RememberTarget(worm, deltaTime);
        if (worm.Phase != SandwormPhase.Thump && worm.Phase != SandwormPhase.Retreat
            && ((seen == null && TargetsAllFar(worm, targets))
                || !SandwormGround.IsNearDesert(chunks, worm.Position.X, worm.Position.Z, SandwormConfig.DesertLeaveBlocks)))
            worm.Brain.BeginRetreat();
        worm.Brain.Enraged = worm.IsEnraged;
        worm.Brain.CanCall = _brood.CanCall;
        // The fury climbs as its health falls, smoothly, so the fight grows harder all the way down
        worm.Brain.Aggression = MathUtils.SmoothStep(0f, 1f, 1f - worm.Health / (float)Math.Max(1, worm.MaxHealth));
        var velocity = seen != null && PickBody(worm, targets) is { } body ? body.Velocity : Vector3.Zero;
        worm.Update(deltaTime, target, (x, z) => SandwormGround.At(chunks, x, z), velocity);
        BillEruptions(worm, targets);
    }

    // Keeps the worm digging toward where it last saw a target for TargetMemorySeconds after it loses it, so a
    // dropped target never parks it mid-fight; null once that memory has run out
    private Vector3? RememberTarget(Sandworm worm, float deltaTime)
    {
        if (!_lastTargets.TryGetValue(worm, out var memory)) return null;
        var age = memory.Age + deltaTime;
        if (age > SandwormConfig.TargetMemorySeconds)
        {
            _lastTargets.Remove(worm);
            return null;
        }

        _lastTargets[worm] = (memory.Point, age);
        return memory.Point;
    }

    // The nearest target within hunt range, preferring one a hit can hurt over an immune one (which a hovering
    // camera still gets chased by when it is alone). Any biome counts: the worm burrows through any ground and
    // UpdateWorm's desert leash is what keeps the fight home
    private static Vector3? PickTarget(Sandworm worm, IReadOnlyList<IMobTarget> targets) =>
        PickBody(worm, targets) is { } body ? body.Eye - new Vector3(0f, Camera.EyeHeight * 0.5f, 0f) : null;

    // The target PickTarget aims at, whose velocity the worm leads
    private static IMobTarget? PickBody(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        IMobTarget? best = null;
        var bestImmune = true;
        var bestDistance = float.MaxValue;
        var range = SandwormConfig.HuntRadiusBlocks * SandwormConfig.HuntRadiusBlocks;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsDead) continue;
            var eye = target.Eye;
            var dx = eye.X - worm.Position.X;
            var dz = eye.Z - worm.Position.Z;
            var distance = dx * dx + dz * dz;
            if (distance > range) continue;
            if (best != null && (bestImmune == target.IsImmune ? distance >= bestDistance : !bestImmune)) continue;
            best = target;
            bestImmune = target.IsImmune;
            bestDistance = distance;
        }

        return best;
    }

    // With nobody left near enough, a worm gives up at once (a target merely out of the desert only starts the
    // brain's idle clock, which retreats later)
    private static bool TargetsAllFar(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        if (targets.Count == 0) return false;
        var limit = SandwormConfig.DespawnRadiusBlocks * SandwormConfig.DespawnRadiusBlocks;
        return MobTargets.MinHorizontalDistanceSquared(targets, worm.Position) > limit;
    }

    // The chomp and the dash's contact: every non-immune target the contact touches takes the hit, then the worm rests
    private void Bite(Sandworm worm, IReadOnlyList<IMobTarget> targets)
    {
        if (!worm.CanHit || worm.Brain.Contact == SandwormContact.None) return;
        var chomp = worm.Brain.Contact == SandwormContact.Chomp;
        var landed = false;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead || !worm.Touches(target.Eye, out var from)) continue;
            var away = new Vector3(target.Eye.X - from.X, 0f, target.Eye.Z - from.Z);
            if (away.LengthSquared() < 0.01f)
                away = new Vector3(MathF.Sin(worm.Facing), 0f, MathF.Cos(worm.Facing));
            var damage = chomp ? SandwormConfig.ChompDamage : SandwormConfig.DashDamage;
            // The chomp bursts up from under the player (no guard faces down); the dash is a charging body
            if (!target.TakeHit(damage, chomp ? HitKind.Area : HitKind.Heavy, away,
                    chomp ? SandwormConfig.ChompKnockback : SandwormConfig.DashKnockback,
                    chomp ? SandwormConfig.ChompLift : 0f, worm.Type.DisplayName))
                continue;
            DamageDealtThisFrame += damage;
            landed = true;
        }

        if (landed) worm.NoteHit();
    }

    private void DropLoot(Sandworm worm, ChunkManager chunks, DropManager drops)
    {
        if (worm.Type.LootTable == null) return;
        _loot.Clear();
        var (x, y, z) = worm.Position.BlockCell();
        worm.Type.LootTable.Roll(new LootContext(x, y, z, 0), _loot);
        // The head may be under the sand when it dies: the loot is tossed from above the surface
        var origin = worm.Position with { Y = MathF.Max(worm.Position.Y, SandwormGround.At(chunks, worm.Position.X, worm.Position.Z).SurfaceY) };
        drops.SpawnAllAt(_loot, origin, MobLoot.RandomToss);
    }
}
