using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The giant wasp: it drifts about its paper nest (<see cref="Home"/>) and minds nobody until it is hurt or its nest
/// is (<see cref="Provoke"/>). Angry, it circles whoever did it, dives at their chest, stings
/// (<see cref="ImpactEvent"/>, a short poison) and backs off to circle again, until its anger has run out or they are
/// <see cref="WaspConfig.LeashBlocks"/> from its nest; then it flies home. It never comes down to rest. Its nest lets
/// it out and counts it (<see cref="Simulation.Nests.WaspNests"/>). Main thread only.
/// </summary>
public sealed class GiantWasp : FlyingAnimal
{
    /// <summary>The entity file name (<c>assets/data/entities/giant_wasp.json</c>).</summary>
    public const string EntityName = "giant_wasp";

    public const string StingClip = "sting";

    /// <summary>Timeline event on the sting clip at which the stinger goes in.</summary>
    public const string ImpactEvent = "impact";

    private const string PoisonEffect = "poison";

    /// <summary>How the wasp flies.</summary>
    public static readonly FlightTuning Tuning = new(
        WaspConfig.CruiseSpeed, WaspConfig.VerticalSpeed, WaspConfig.Acceleration,
        WaspConfig.HoverMinBlocks, WaspConfig.HoverMaxBlocks, WaspConfig.MinClearanceBlocks,
        WaspConfig.BobBlocks, WaspConfig.BobHz);

    private readonly float _circleBlocks = Roll(WaspConfig.CircleMinBlocks, WaspConfig.CircleMaxBlocks);
    private float _circleSide = Random.Shared.Next(2) == 0 ? 1f : -1f;
    private float _blockedSeconds;

    private float _anger;
    private IMobTarget? _quarry;
    private Vector3? _wrongedFrom;
    private Vector3 _angeredAt;
    private bool _alarm;

    private float _stingCooldown;
    private float _dive;
    private float _backOff;

    private Vector3 _roamGoal;
    private float _roamTimer;
    private float _awaySeconds;

    public GiantWasp(EntityType type, Vector3 position, bool spawnIn = true) : base(type, position, Tuning, spawnIn)
    {
        _roamGoal = position;
    }

    /// <summary>The middle of the nest it belongs to, or null for a wasp without one (its nest was broken, or it never
    /// had any). Authoritative side.</summary>
    public Vector3? Home { get; set; }

    /// <summary>Whether it is out for somebody. Authoritative side; a mirror knows its <see cref="FlyingAnimal.IsChasing"/>.</summary>
    public bool IsAngry => _anger > 0f;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.GiantWasp;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WaspConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WaspConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WaspConfig.ShoveSpeed;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsChasing || base.ShowsHealthbar;

    /// <inheritdoc />
    public override string AttackClip => StingClip;

    /// <inheritdoc />
    protected override bool Perches => false;

    /// <inheritdoc />
    protected override (string Idle, string Move) GroundClips => (EntityAnimator.IdleClip, EntityAnimator.FlyClip);

    /// <inheritdoc />
    protected override (string Idle, string Move) AirClips(bool chasing) => (EntityAnimator.IdleClip, EntityAnimator.FlyClip);

    // It never perches, so neither action is ever started
    /// <inheritdoc />
    protected override int TakeoffAction => 0;

    /// <inheritdoc />
    protected override int LandAction => 0;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips and a sting
    /// clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type) =>
        EntityContract.RequireFlyer(type, "GiantWasp", StingClip, ImpactEvent);

    /// <summary>Angers it at <paramref name="quarry"/> (null: whoever is nearest) for
    /// <see cref="WaspConfig.AngerSeconds"/>. Authoritative side.</summary>
    public void Provoke(IMobTarget? quarry)
    {
        if (IsDying) return;
        if (!IsAngry)
        {
            _angeredAt = Position;
            _stingCooldown = Roll(WaspConfig.FirstStingMinSeconds, WaspConfig.FirstStingMaxSeconds);
        }
        _anger = WaspConfig.AngerSeconds;
        _quarry = quarry ?? _quarry;
    }

    /// <summary>Lets its anger go (the smoke of a fire under its nest).</summary>
    public void CalmDown()
    {
        _anger = 0f;
        _quarry = null;
        _dive = 0f;
    }

    /// <summary>True once after a blow: the wasps and the nests near it are to hear of it.</summary>
    public bool TakeAlarm()
    {
        var alarm = _alarm;
        _alarm = false;
        return alarm;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0) return;
        Provoke(null);
        _alarm = true;
    }

    /// <inheritdoc />
    protected override void OnWronged(Vector3 from) => _wrongedFrom = from;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (!IsAngry) return false;
        // Whoever stands nearest to where the blow came from dealt it
        if (_wrongedFrom is { } from)
        {
            _wrongedFrom = null;
            var nearest = MobTargets.Nearest(targets, from);
            if (nearest >= 0) _quarry = targets[nearest];
        }

        var anchor = Home ?? _angeredAt;
        if (_quarry is not { } quarry || (!quarry.IsDead
                && Vector3.DistanceSquared(quarry.Eye, anchor) <= WaspConfig.LeashBlocks * WaspConfig.LeashBlocks))
            return true;
        CalmDown();
        return false;
    }

    /// <inheritdoc />
    public override IMobTarget? Quarry => IsAngry ? _quarry : null;

    /// <inheritdoc />
    public override bool HasStrayed => Home != null && _awaySeconds > WaspConfig.LostSeconds;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _anger = MathF.Max(0f, _anger - scaledDelta);
        _stingCooldown = MathF.Max(0f, _stingCooldown - scaledDelta);
        _backOff = MathF.Max(0f, _backOff - scaledDelta);
        if (_dive <= 0f) return;
        _dive -= scaledDelta;
        if (_dive <= 0f) _stingCooldown = MathF.Max(_stingCooldown, WaspConfig.MissedDiveCooldownSeconds);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        var distance = Vector3.Distance(Position, ChestOf(target.Eye));
        if (_dive > 0f)
        {
            if (distance > WaspConfig.StingStartBlocks) return Vector3.Zero;
            _dive = 0f;
            _stingCooldown = Roll(WaspConfig.StingCooldownMinSeconds, WaspConfig.StingCooldownMaxSeconds);
            StartAttack();
            return Vector3.Zero;
        }

        if (_stingCooldown <= 0f && _backOff <= 0f && distance <= WaspConfig.DiveRangeBlocks
            && SeesTarget(Position, target, chunks))
            _dive = WaspConfig.DiveSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void FlyToward(IMobTarget? target, Vector3? goal, float deltaTime, ChunkManager chunks)
    {
        if (target == null)
        {
            if (Home is { } home && !IsDying) FlyHome(home, deltaTime, chunks);
            else Fly(goal, chasing: false, (goal == null ? 1f : MobConfig.MobWanderSpeedFactor) * MoveFactor, deltaTime, chunks);
            return;
        }

        _awaySeconds = 0f;
        if (_backOff > 0f)
            Fly(BackOffSpot(target.Eye), chasing: true, MoveFactor, deltaTime, chunks, faceGoal: false);
        else if (_dive > 0f || Animation.IsPlaying(StingClip))
            Fly(StingSpot(target.Eye), chasing: true, WaspConfig.DiveSpeedFactor * MoveFactor, deltaTime, chunks, faceGoal: false);
        else
            Fly(CircleSpot(target.Eye, deltaTime), chasing: true, MoveFactor, deltaTime, chunks, faceGoal: false);
    }

    // A point ahead of it on its circle round the eye, at its own height over it; held up by a wall it goes the other way round
    private Vector3 CircleSpot(Vector3 eye, float deltaTime)
    {
        var velocity = Velocity;
        var held = velocity.X * velocity.X + velocity.Z * velocity.Z
                   < WaspConfig.CircleBlockedSpeed * WaspConfig.CircleBlockedSpeed;
        _blockedSeconds = held ? _blockedSeconds + deltaTime : 0f;
        if (_blockedSeconds > WaspConfig.CircleBlockedSeconds)
        {
            _circleSide = -_circleSide;
            _blockedSeconds = 0f;
        }

        var angle = MathF.Atan2(Position.Z - eye.Z, Position.X - eye.X) + _circleSide * WaspConfig.CircleLeadRadians;
        return eye + new Vector3(MathF.Cos(angle) * _circleBlocks, HoverHeight, MathF.Sin(angle) * _circleBlocks);
    }

    // Short of the chest on its own side, so it stings from in front of somebody's eyes and not from inside them
    private Vector3 StingSpot(Vector3 eye)
    {
        var away = new Vector3(Position.X - eye.X, 0f, Position.Z - eye.Z);
        away = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : -Forward;
        return ChestOf(eye) + away * WaspConfig.StingStandOffBlocks;
    }

    private Vector3 BackOffSpot(Vector3 eye)
    {
        var away = new Vector3(Position.X - eye.X, 0f, Position.Z - eye.Z);
        away = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : -Forward;
        return eye + away * WaspConfig.BackOffBlocks + Vector3.UnitY * WaspConfig.BackOffRiseBlocks;
    }

    // Back to the nest at full speed from afar, else a new point about it every few seconds. "Chasing" only lifts the
    // hover band: a nest may hang high over the floor
    private void FlyHome(Vector3 home, float deltaTime, ChunkManager chunks)
    {
        if (Vector3.DistanceSquared(Position, home) > WaspConfig.FarBlocks * WaspConfig.FarBlocks)
        {
            _awaySeconds += deltaTime;
            Fly(home - Vector3.UnitY * WaspConfig.RoamBelowBlocks, chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        _awaySeconds = 0f;
        _roamTimer -= deltaTime;
        if (_roamTimer <= 0f)
        {
            _roamTimer = Roll(WaspConfig.RoamRepickMinSeconds, WaspConfig.RoamRepickMaxSeconds);
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var distance = WaspConfig.RoamRadiusBlocks * MathF.Sqrt(Random.Shared.NextSingle());
            _roamGoal = home + new Vector3(MathF.Cos(angle) * distance,
                Roll(-WaspConfig.RoamBelowBlocks, WaspConfig.RoamAboveBlocks), MathF.Sin(angle) * distance);
        }
        Fly(_roamGoal, chasing: true, MobConfig.MobWanderSpeedFactor * MoveFactor, deltaTime, chunks);
    }

    /// <inheritdoc />
    public override bool TryTakeStrike()
    {
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        _backOff = WaspConfig.BackOffSeconds;
        return true;
    }

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) =>
        Vector3.DistanceSquared(Position, ChestOf(eye)) <= WaspConfig.StingReach * WaspConfig.StingReach;

    /// <inheritdoc />
    public override int StrikeDamage => WaspConfig.StingDamage;

    /// <inheritdoc />
    public override string? StrikeEffect => PoisonEffect;

    /// <inheritdoc />
    public override float StrikeEffectScale => WaspConfig.StingPoisonScale;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WaspConfig.KnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => WaspConfig.KnockbackLift;
}
