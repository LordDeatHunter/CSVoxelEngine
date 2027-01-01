using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The vulture: the desert's scavenger, big, ragged and slow. Left alone it wheels high on set wings
/// (<see cref="SoarClip"/>, <see cref="GlideTurnClip"/>), beating itself back up one heavy <see cref="FlapClip"/> at a
/// time. What draws it is death: over carrion (<see cref="Brief"/>, the manager's <c>Scavenging</c>) it circles, then
/// comes down beside it, hops to it and feeds with its wings half open, a bite at each <see cref="TearEvent"/>
/// (<see cref="TakeBite"/>); over a weakened player it only circles and waits. It is no hunter: a healthy player is
/// left alone, and one who walks up to it on the ground sends it into the air. Only a player who is badly hurt
/// (<see cref="VultureConfig.DiveHealthFraction"/>) or who hit it (<see cref="IsProvoked"/>) is prey: it wheels
/// over them and stoops (<see cref="DiveClip"/>), throwing its feet in at the end (<see cref="RakeClip"/>), or
/// pecks from the ground. At night it roosts where it lands. Main thread only.
/// </summary>
public sealed class Vulture : FlyingAnimal
{
    /// <summary>The entity file name (<c>assets/data/entities/vulture.json</c>).</summary>
    public const string EntityName = "vulture";

    public const string SoarClip = "soar";
    public const string GlideTurnClip = "glide_turn";
    public const string FlapClip = "flap";
    public const string DiveClip = "dive";
    public const string RakeClip = "rake";
    public const string PeckClip = "peck";
    public const string FeedClip = "feed";
    public const string HopClip = "hop";
    public const string TakeoffClip = "takeoff";
    public const string LandClip = "land";

    /// <summary>Timeline event on the rake and peck clips at which the talons or the beak strike.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the flap clip's downstroke, the moment the flap lifts it.</summary>
    public const string BeatEvent = "beat";

    /// <summary>Timeline event on the feed clip at each tug of the beak: one bite off the carrion.</summary>
    public const string TearEvent = "tear";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int RakeAction = 0;
    private const int PeckAction = 1;
    private const int FeedAction = 2;
    private const int TakeoffActionIndex = 3;
    private const int LandActionIndex = 4;
    private const int FlapActionIndex = 5;

    // What a mirror cannot read from its velocity, beside the flyer's own two bits
    private const byte DivingBit = 4;
    private const byte CirclingBit = 8;
    private const byte FlyerBits = 3;

    /// <summary>How the vulture flies.</summary>
    public static readonly FlightTuning Tuning = new(
        VultureConfig.CruiseSpeed, VultureConfig.VerticalSpeed, VultureConfig.Acceleration,
        VultureConfig.HoverMinBlocks, VultureConfig.HoverMaxBlocks, VultureConfig.MinClearanceBlocks,
        VultureConfig.BobBlocks, VultureConfig.BobHz);

    private float _anger;
    private float _strikeCooldown = VultureConfig.StrikeMinSeconds;
    private bool _diving;
    private float _diveLeft;
    private bool _circling;
    private Vector3? _carrion;
    private Vector3? _spurned;
    private Vector3? _watched;
    private float _circleLeft;
    private float _wary;
    private float _hopLeft = VultureConfig.HopGiveUpSeconds;
    private float _feedIn;
    private float _flapIn = Roll(VultureConfig.FlapMinSeconds, VultureConfig.FlapMaxSeconds);
    private readonly float _seat = Roll(0f, MathF.Tau);

    public Vulture(EntityType type, Vector3 position, bool spawnIn = true) : base(type, position, Tuning, spawnIn)
    {
    }

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Vulture;

    /// <inheritdoc />
    protected override float BaseBodyHeight => VultureConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => VultureConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => VultureConfig.ShoveSpeed;

    /// <inheritdoc />
    public override string AttackClip => RakeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 6;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        PeckAction => PeckClip,
        FeedAction => FeedClip,
        TakeoffActionIndex => TakeoffClip,
        LandActionIndex => LandClip,
        FlapActionIndex => FlapClip,
        _ => RakeClip,
    };

    /// <inheritdoc />
    protected override (string Idle, string Move) GroundClips => (EntityAnimator.IdleClip, HopClip);

    // Stooping it holds its dive; after prey it beats its wings; calm it rides set wings, banked while it wheels
    /// <inheritdoc />
    protected override (string Idle, string Move) AirClips(bool chasing) =>
        _diving ? (DiveClip, DiveClip)
        : chasing ? (EntityAnimator.FlyClip, EntityAnimator.FlyClip)
        : _circling ? (GlideTurnClip, GlideTurnClip)
        : (SoarClip, SoarClip);

    /// <inheritdoc />
    protected override int TakeoffAction => TakeoffActionIndex;

    /// <inheritdoc />
    protected override int LandAction => LandActionIndex;

    /// <inheritdoc />
    protected override (float Min, float Max) AirSeconds => (VultureConfig.AirMinSeconds, VultureConfig.AirMaxSeconds);

    /// <summary>Whether somebody has hurt it lately: it then turns on whoever is near.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <summary>Whether it is stooping at its prey right now.</summary>
    public bool IsDiving => _diving;

    /// <summary>Whether it wheels round a point rather than flies somewhere.</summary>
    public bool IsCircling => _circling;

    /// <summary>The carrion it is after, or null.</summary>
    public Vector3? Carrion => _carrion;

    /// <summary>Whether it stands at its carrion, close enough to feed.</summary>
    public bool AtCarrion => IsPerched && _carrion is { } meat && InReach(meat, VultureConfig.FeedReach);

    /// <summary>Whether a player whose health is at <paramref name="healthFraction"/> of its pool is prey to a
    /// vulture nobody provoked: only one badly hurt.</summary>
    public static bool IsPrey(float healthFraction) => healthFraction <= VultureConfig.DiveHealthFraction;

    /// <summary>Whether a vulture circles over a player whose health is at <paramref name="healthFraction"/>.</summary>
    public static bool IsWatched(float healthFraction) => healthFraction <= VultureConfig.WatchHealthFraction;

    /// <summary>Whether a vulture on the ground centered at <paramref name="center"/> can peck a player whose eye
    /// is at <paramref name="eye"/>.</summary>
    public static bool InPeckReach(Vector3 center, Vector3 eye) =>
        MobTargets.InMeleeReach(center, eye, VultureConfig.PeckReach);

    /// <summary>Whether the talons of a vulture centered at <paramref name="center"/> reach a player whose eye is
    /// at <paramref name="eye"/>: the chest within <see cref="VultureConfig.RakeReach"/> in 3D.</summary>
    public static bool InRakeReach(Vector3 center, Vector3 eye) =>
        Vector3.DistanceSquared(center, ChestOf(eye)) <= VultureConfig.RakeReach * VultureConfig.RakeReach;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with every clip the vulture plays,
    /// the impact event on its rake and its peck, the beat on its flap and the tear on its feed.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireFlyer(type, "Vulture", RakeClip, ImpactEvent);
        EntityContract.RequireEvent(type, "Vulture", EntityContract.RequireClip(type, "Vulture", PeckClip), ImpactEvent);
        EntityContract.RequireEvent(type, "Vulture", EntityContract.RequireClip(type, "Vulture", FlapClip), BeatEvent);
        EntityContract.RequireEvent(type, "Vulture", EntityContract.RequireClip(type, "Vulture", FeedClip), TearEvent);
        foreach (var clip in (string[])[SoarClip, GlideTurnClip, DiveClip, HopClip, TakeoffClip, LandClip])
            EntityContract.RequireClip(type, "Vulture", clip);
    }

    /// <summary>
    /// What the world tells it each frame (the manager's <c>Scavenging</c>, authoritative side): the nearest
    /// <paramref name="carrion"/> in its range, the nearest weakened player it would circle over
    /// (<paramref name="watched"/>, an eye), and whether somebody a hit could hurt stands too close to it
    /// (<paramref name="crowded"/>), which sends a vulture on the ground into the air.
    /// </summary>
    public void Brief(Vector3? carrion, Vector3? watched, bool crowded)
    {
        if (carrion is { } spot && _spurned is { } left && Vector3.DistanceSquared(spot, left) < 1f) carrion = null;
        if (carrion != null && _carrion == null) BeginCircling();
        _carrion = carrion;
        _watched = watched;
        if (!crowded || IsProvoked || !IsPerched || IsAsleep) return;
        _wary = VultureConfig.WarySeconds;
        // It drops its meal to get away
        if (Animation.IsPlaying(FeedClip)) Animation.CutAction();
        LeavePerch();
    }

    /// <summary>True once per tug of its beak at the carrion it stands at (its feed clip's tear): the manager then
    /// takes a bite off that carrion.</summary>
    public bool TakeBite() => Animation.ConsumeEvent(TearEvent) && AtCarrion;

    // The wheel over a meal lasts a while before it dares come down
    private void BeginCircling()
    {
        _circleLeft = Roll(VultureConfig.CircleMinSeconds, VultureConfig.CircleMaxSeconds);
        _hopLeft = VultureConfig.HopGiveUpSeconds;
    }

    /// <inheritdoc />
    protected override bool KeepsPerch => _carrion != null;

    /// <inheritdoc />
    protected override float PerchedSpeed =>
        _carrion is { } meat && !InReach(meat, VultureConfig.FeedReach) && !Animation.IsActionPlaying ? VultureConfig.HopSpeed : 0f;

    /// <inheritdoc />
    protected override Vector3 PerchedMove(Vector3 wanderMove, float deltaTime)
    {
        if (_carrion is not { } meat) return Vector3.Zero;
        var to = new Vector3(meat.X - Position.X, 0f, meat.Z - Position.Z);
        if (to.LengthSquared() < 1e-4f) return Vector3.Zero;
        FaceYaw(YawOf(to), deltaTime);
        return Vector3.Normalize(to);
    }

    // It comes down beside its meal, at its own place in the ring round it, so a wake does not land in one heap
    /// <inheritdoc />
    protected override Vector3? ChoosePerchSpot(ChunkManager chunks) =>
        _carrion is { } meat
            ? meat + new Vector3(MathF.Cos(_seat), 0f, MathF.Sin(_seat)) * VultureConfig.LandBesideBlocks
            : null;

    // Down at a meal it has no time for wires
    /// <inheritdoc />
    protected override bool LikesWires => _carrion == null;

    /// <inheritdoc />
    protected override bool StaysPerchedNear(IMobTarget target) => InPeckReach(Position, target.Eye);

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked && _carrion == null;

    /// <inheritdoc />
    public override byte Posture =>
        (byte)(base.Posture | (_diving ? DivingBit : 0) | (_circling ? CirclingBit : 0));

    /// <inheritdoc />
    public override byte PostureShowing(string clip) => clip switch
    {
        DiveClip => DivingBit,
        GlideTurnClip => CirclingBit,
        _ => base.PostureShowing(clip),
    };

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        var diving = (posture & DivingBit) != 0;
        var circling = (posture & CirclingBit) != 0;
        var changed = diving != _diving || circling != _circling;
        _diving = diving;
        _circling = circling;
        base.MirrorPosture((byte)(posture & FlyerBits));
        if (changed) RefreshGait();
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        // A wire did it, and nobody is to blame
        if (amount > 0 && !IsFrightened) _anger = VultureConfig.AngerSeconds;
    }

    // Angry it minds whoever is near; calm only the badly hurt
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (IsProvoked)
            return NearestThreatSquared(targets) <= VultureConfig.AngerRangeBlocks * VultureConfig.AngerRangeBlocks;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead || !IsPrey(target.HealthFraction)) continue;
            var dx = target.Eye.X - Position.X;
            var dz = target.Eye.Z - Position.Z;
            if (dx * dx + dz * dz <= VultureConfig.PreyRangeBlocks * VultureConfig.PreyRangeBlocks) return true;
        }
        return false;
    }

    // The nearest player may be a healthy one standing beside the dying one: that one it leaves be
    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => !IsProvoked && !IsPrey(target.HealthFraction);

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _strikeCooldown = MathF.Max(0f, _strikeCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
        _wary = MathF.Max(0f, _wary - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_strikeCooldown > 0f || _diving) return Vector3.Zero;

        if (IsPerched)
        {
            if (InPeckReach(Position, target.Eye)) Strike(PeckAction);
            return Vector3.Zero;
        }

        if (dist > VultureConfig.DiveRangeBlocks || !SeesTarget(Position, target, chunks)) return Vector3.Zero;
        _diving = true;
        _diveLeft = VultureConfig.DiveMaxSeconds;
        RefreshGait();
        return Vector3.Zero;
    }

    private void Strike(int action)
    {
        StartAttack(action);
        _strikeCooldown = Roll(VultureConfig.StrikeMinSeconds, VultureConfig.StrikeMaxSeconds);
    }

    private void EndDive()
    {
        if (!_diving) return;
        _diving = false;
        _strikeCooldown = MathF.Max(_strikeCooldown, Roll(VultureConfig.StrikeMinSeconds, VultureConfig.StrikeMaxSeconds));
        RefreshGait();
    }

    // Down at its meal it feeds, tug after tug; one that cannot get to it gives that meal up
    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        if (!IsPerched || _carrion is not { } meat) return;
        if (!InReach(meat, VultureConfig.HopRangeBlocks))
        {
            LeavePerch();
            return;
        }

        if (!InReach(meat, VultureConfig.FeedReach))
        {
            _hopLeft -= deltaTime;
            if (_hopLeft > 0f) return;
            _spurned = meat;
            _carrion = null;
            return;
        }

        // The pause between two tugs runs from the end of the last
        if (!IsGrounded || Animation.IsActionPlaying) return;
        _feedIn -= deltaTime;
        if (_feedIn > 0f) return;
        _feedIn = Roll(VultureConfig.FeedPauseMinSeconds, VultureConfig.FeedPauseMaxSeconds);
        StartAttack(FeedAction);
    }

    /// <inheritdoc />
    protected override void FlyToward(IMobTarget? target, Vector3? goal, float deltaTime, ChunkManager chunks)
    {
        if (target != null)
        {
            SetCircling(false);
            Hunt(target, deltaTime, chunks);
            return;
        }

        EndDive();
        // Coming down: to the spot it chose beside its meal, or straight down to whatever ground is below
        if (HeadsForPerch && goal is { } perch)
        {
            SetCircling(false);
            Fly(perch + new Vector3(0f, BodyHeight, 0f), chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        if (WantsDown)
        {
            SetCircling(false);
            Fly(Position - new Vector3(0f, VultureConfig.VerticalSpeed, 0f), chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        // Over carrion it wheels until it dares come down
        if (_carrion != null && _wary <= 0f)
        {
            _circleLeft -= deltaTime;
            if (_circleLeft <= 0f) CutAirTime(0f);
        }

        var center = _carrion ?? _watched ?? goal ?? Position;
        Wheel(center, deltaTime, chunks);
        TickFlaps(deltaTime);
    }

    // After its prey: wheeling overhead until the strike is due, then the stoop and the rake at its end
    private void Hunt(IMobTarget target, float deltaTime, ChunkManager chunks)
    {
        var chest = ChestOf(target.Eye);
        if (Animation.IsPlaying(RakeClip))
        {
            Fly(chest, chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        if (!_diving)
        {
            Fly(OrbitPoint(target.Eye, target.Eye.Y + HoverHeight * 0.6f), chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        _diveLeft -= deltaTime;
        if (!Animation.IsActionPlaying
            && Vector3.DistanceSquared(Position, chest) <= VultureConfig.RakeTriggerBlocks * VultureConfig.RakeTriggerBlocks)
        {
            EndDive();
            Strike(RakeAction);
        }
        else if (_diveLeft <= 0f)
        {
            EndDive();
        }

        Fly(chest, chasing: true, VultureConfig.DiveSpeedFactor * MoveFactor, deltaTime, chunks);
    }

    // The calm circle: round the center at its own height over the ground, gliding
    private void Wheel(Vector3 center, float deltaTime, ChunkManager chunks)
    {
        var bottom = Position.Y - BodyHeight * 0.5f;
        var height = FlightSteering.GroundBelow(chunks, Position, bottom, MobConfig.MobFlightGroundProbeBlocks) is { } depth
            ? Position.Y - depth + HoverHeight
            : Position.Y;
        SetCircling(InReach(center, VultureConfig.CircleRadiusBlocks * 1.6f));
        Fly(OrbitPoint(center, height), chasing: false, MoveFactor, deltaTime, chunks,
            (VultureConfig.GlideSinkSpeed, VultureConfig.GlideGravity));
    }

    // The point a little further round the circle than where it is: steering for it carries it round
    private Vector3 OrbitPoint(Vector3 center, float height)
    {
        var angle = MathF.Atan2(Position.Z - center.Z, Position.X - center.X) + VultureConfig.CircleLeadRadians;
        return new Vector3(center.X + MathF.Cos(angle) * VultureConfig.CircleRadiusBlocks, height,
            center.Z + MathF.Sin(angle) * VultureConfig.CircleRadiusBlocks);
    }

    private void SetCircling(bool circling)
    {
        if (circling == _circling) return;
        _circling = circling;
        RefreshGait();
    }

    private bool InReach(Vector3 point, float blocks) =>
        Vector2.DistanceSquared(new Vector2(Position.X, Position.Z), new Vector2(point.X, point.Z)) <= blocks * blocks;

    // One flap is one play of the flap clip, and its downstroke is the one boost it gives: below its height every
    // FlapMin..MaxSeconds, back to back while far under it, never above it or over another clip
    private void TickFlaps(float deltaTime)
    {
        if (Animation.ConsumeEvent(BeatEvent)) SetVelocity(Velocity with { Y = VultureConfig.FlapBoostSpeed });
        _flapIn -= deltaTime;
        var below = FlightAimHeight - Position.Y;
        if (IsDying || below <= 0f || Animation.IsActionPlaying) return;
        if (_flapIn > 0f && below < VultureConfig.FlapClimbBlocks) return;
        _flapIn = Roll(VultureConfig.FlapMinSeconds, VultureConfig.FlapMaxSeconds);
        StartAttack(FlapActionIndex);
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) =>
        IsPerched ? InPeckReach(Position, eye) : InRakeReach(Position, eye);

    /// <inheritdoc />
    public override int StrikeDamage => IsPerched ? VultureConfig.PeckDamage : VultureConfig.RakeDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        IsPerched ? VultureConfig.PeckKnockbackSpeed : VultureConfig.RakeKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => IsPerched ? 0f : VultureConfig.RakeKnockbackLift;
}
