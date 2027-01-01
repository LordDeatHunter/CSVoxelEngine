using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Perching;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// The pterodactyl: five blocks from wing tip to wing tip, it glides in wide circles under the ceiling
/// (<see cref="SoarClip"/>, <see cref="GlideTurnClip"/>) and rests on ledges, pillars and trunks. Every circle is looked over
/// for room for its wings before it is flown (<see cref="WingRoom.CircleAt"/>). A player below it in the open is prey: with
/// the whole way clear, down to them and out again, it stoops (<see cref="DiveClip"/>), strikes at the bottom
/// (<see cref="StrikeClip"/>) and pulls up. A player beside a wall or under a tree is left alone, and a dive that finds
/// something in its way is given up, never flown into it. The dive and the circle ride its <see cref="Posture"/> to a client.
/// Main thread only.
/// </summary>
public sealed class Pterodactyl(EntityType type, Vector3 position, bool spawnIn = true)
    : FlyingAnimal(type, position, Tuning, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/pterodactyl.json</c>).</summary>
    public const string EntityName = "pterodactyl";

    public const string SoarClip = "soar";
    public const string GlideTurnClip = "glide_turn";
    public const string FlapClip = "flap";
    public const string DiveClip = "dive";
    public const string StrikeClip = "strike";
    public const string CallClip = "call";
    public const string HopClip = "hop";
    public const string TakeoffClip = "takeoff";
    public const string LandClip = "land";

    /// <summary>Timeline event on the strike clip at which the beak hits.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the call clip at which the call is heard.</summary>
    public const string CallEvent = "call";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int StrikeAction = 0;
    private const int CallAction = 1;
    private const int TakeoffActionIndex = 2;
    private const int LandActionIndex = 3;
    private const int FlapAction = 4;

    // What a mirror cannot read from its velocity, beside the flyer's own two bits
    private const byte DivingBit = 4;
    private const byte CirclingBit = 8;
    private const byte FlyerBits = 3;

    // The trunk with its long head, and in the air a box for either wing
    private static readonly BodyPart[] Aloft =
        [new(0.2f, 0f, 0.55f, 0.6f, 0.5f), new(0f, 1.45f, 0.6f, 0.85f, 0.35f), new(0f, -1.45f, 0.6f, 0.85f, 0.35f)];

    /// <summary>How it flies.</summary>
    public static readonly FlightTuning Tuning = new(
        PterodactylConfig.CruiseSpeed, PterodactylConfig.VerticalSpeed, PterodactylConfig.Acceleration,
        PterodactylConfig.HoverMinBlocks, PterodactylConfig.HoverMaxBlocks, PterodactylConfig.MinClearanceBlocks,
        PterodactylConfig.BobBlocks, PterodactylConfig.BobHz);

    private enum DivePhase : byte { None, Stoop, PullUp }

    private DivePhase _dive;
    private bool _divingMirrored;
    private Vector3 _diveAlong;
    private float _diveLeft;
    private float _strikeCooldown = PterodactylConfig.DiveMinSeconds * 0.5f;
    private WingCircle? _circle;
    private bool _circling;
    private float _circleLeft;
    private float _circleCheckIn;
    private float _flapIn = Roll(PterodactylConfig.FlapMinSeconds, PterodactylConfig.FlapMaxSeconds);
    private float _callIn = Roll(PterodactylConfig.IdleCallMinSeconds, PterodactylConfig.IdleCallMaxSeconds);

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Pterodactyl;

    /// <inheritdoc />
    protected override float BaseBodyHeight => PterodactylConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => PterodactylConfig.HalfExtent;

    /// <inheritdoc />
    protected override ReadOnlySpan<BodyPart> BodyBoxes => IsPerched ? default : Aloft;

    /// <inheritdoc />
    public override float ShoveSpeed => PterodactylConfig.ShoveSpeed;

    // At home under a roof
    /// <inheritdoc />
    protected override bool StaysOutdoors(bool chasing) => false;

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => PterodactylConfig.NoticeRangeBlocks;

    /// <summary>Whether it is stooping at its prey right now.</summary>
    public bool IsDiving => _dive == DivePhase.Stoop || _divingMirrored;

    /// <inheritdoc />
    public override string AttackClip => StrikeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 5;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        CallAction => CallClip,
        TakeoffActionIndex => TakeoffClip,
        LandActionIndex => LandClip,
        FlapAction => FlapClip,
        _ => StrikeClip,
    };

    /// <inheritdoc />
    protected override (string Idle, string Move) GroundClips => (EntityAnimator.IdleClip, HopClip);

    /// <inheritdoc />
    protected override (string Idle, string Move) AirClips(bool chasing) =>
        IsDiving ? (DiveClip, DiveClip)
        : _circling ? (GlideTurnClip, GlideTurnClip)
        : chasing ? (EntityAnimator.FlyClip, EntityAnimator.FlyClip)
        : (SoarClip, SoarClip);

    /// <inheritdoc />
    protected override int TakeoffAction => TakeoffActionIndex;

    /// <inheritdoc />
    protected override int LandAction => LandActionIndex;

    /// <inheritdoc />
    protected override (float Min, float Max) AirSeconds => (PterodactylConfig.AirMinSeconds, PterodactylConfig.AirMaxSeconds);

    /// <inheritdoc />
    protected override (float Min, float Max) PerchSeconds =>
        (PterodactylConfig.PerchMinSeconds, PterodactylConfig.PerchMaxSeconds);

    /// <inheritdoc />
    public override float DeathSeconds => PterodactylConfig.DeathSeconds;

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? ShrinkAway(feet) : base.ShapeEffect(feet);

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with every clip it plays, the impact event on
    /// its strike and the call on its call.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireFlyer(type, "Pterodactyl", StrikeClip, ImpactEvent);
        foreach (var clip in (string[])[SoarClip, GlideTurnClip, FlapClip, DiveClip, HopClip, TakeoffClip, LandClip])
            EntityContract.RequireClip(type, "Pterodactyl", clip);
        EntityContract.RequireEvent(type, "Pterodactyl", EntityContract.RequireClip(type, "Pterodactyl", CallClip), CallEvent);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        _dive != DivePhase.None
        || NearestThreatSquared(targets) <= PterodactylConfig.NoticeRangeBlocks * PterodactylConfig.NoticeRangeBlocks;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _strikeCooldown = MathF.Max(0f, _strikeCooldown - scaledDelta);

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (Animation.ConsumeEvent(CallEvent)) Voice(SfxLibrary.PterodactylCallGroup);
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        _callIn -= deltaTime;
        if (_callIn > 0f || Animation.IsActionPlaying) return;
        _callIn = Roll(PterodactylConfig.IdleCallMinSeconds, PterodactylConfig.IdleCallMaxSeconds);
        if (IsPerched) StartAttack(CallAction);
        else Voice(SfxLibrary.PterodactylCallGroup);
    }

    // --- The dive ---

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_dive != DivePhase.None || _strikeCooldown > 0f || IsPerched || dist > PterodactylConfig.DiveRangeBlocks
            || Position.Y - target.Eye.Y < PterodactylConfig.DiveMinDropBlocks || !SeesTarget(Position, target, chunks))
            return Vector3.Zero;

        var along = dist > 2f ? toward : FacingDirection;
        if (!HasRoomToDive(chunks, Position, StrikePoint(target), along))
        {
            _strikeCooldown = PterodactylConfig.DiveRetrySeconds;
            return Vector3.Zero;
        }

        _dive = DivePhase.Stoop;
        _diveAlong = along;
        _diveLeft = PterodactylConfig.DiveMaxFlightSeconds;
        SetCircling(false);
        RefreshGait();
        Voice(SfxLibrary.PterodactylDiveGroup);
        return Vector3.Zero;
    }

    /// <summary>Whether its wings have room for the whole dive from <paramref name="from"/> to <paramref name="strike"/> and,
    /// pulling up along the unit <paramref name="along"/>, out again: a player beside a wall, under a tree or in a hole is
    /// not in the open.</summary>
    public static bool HasRoomToDive(ChunkManager chunks, Vector3 from, Vector3 strike, Vector3 along)
    {
        var way = along * PterodactylConfig.PullUpBlocks + new Vector3(0f, PterodactylConfig.PullUpRise, 0f);
        return WingRoom.Clear(chunks, from, strike, PterodactylConfig.WingHalfSpan)
               && WingRoom.Clear(chunks, strike, strike + way, PterodactylConfig.WingHalfSpan);
    }

    // Where the beak goes: over the chest, so the wings clear the ground
    private static Vector3 StrikePoint(IMobTarget target) => ChestOf(target.Eye) + new Vector3(0f, 0.8f, 0f);

    private void FlyDive(IMobTarget? target, float deltaTime, ChunkManager chunks)
    {
        _diveLeft -= deltaTime;
        var ahead = Position + Velocity * PterodactylConfig.DiveLookAheadSeconds;
        var blocked = !WingRoom.ClearAt(chunks, ahead, PterodactylConfig.WingHalfSpan * 0.8f);
        if (_dive == DivePhase.Stoop)
        {
            var to = target == null ? Vector3.Zero : StrikePoint(target) - Position;
            var closing = Vector3.Dot(to, _diveAlong) > 0f || to.Y < -1.5f;
            if (target == null || blocked || !closing || _diveLeft <= 0f || to.Length() < 1f) PullUp();
            else
            {
                if (to.Length() <= PterodactylConfig.StrikeLeadBlocks && !Animation.IsActionPlaying) StartAttack(StrikeAction);
                var flat = to with { Y = 0f };
                if (flat.LengthSquared() > 4f) _diveAlong = Vector3.Normalize(flat);
                RushToward(Vector3.Normalize(to) * PterodactylConfig.DiveSpeed, deltaTime, chunks);
                return;
            }
        }

        if (_diveLeft <= 0f)
        {
            EndDive();
            return;
        }
        // Out again, or straight up where the way on is closed
        var climb = new Vector3(0f, PterodactylConfig.PullUpClimb, 0f);
        if (!blocked) climb += _diveAlong * PterodactylConfig.PullUpSpeed;
        RushToward(climb, deltaTime, chunks);
    }

    private void RushToward(Vector3 velocity, float deltaTime, ChunkManager chunks)
    {
        var steered = Vector3.Lerp(Velocity, velocity, 1f - MathF.Exp(-PterodactylConfig.DiveSteerRate * deltaTime));
        if (Rush(steered, deltaTime, chunks) && _dive == DivePhase.Stoop) PullUp();
    }

    private void PullUp()
    {
        _dive = DivePhase.PullUp;
        _diveLeft = PterodactylConfig.PullUpSeconds;
        RefreshGait();
    }

    private void EndDive()
    {
        if (_dive == DivePhase.None) return;
        _dive = DivePhase.None;
        _strikeCooldown = Roll(PterodactylConfig.DiveMinSeconds, PterodactylConfig.DiveMaxSeconds);
        _circleCheckIn = 0f;
        RefreshGait();
    }

    // --- The calm flight ---

    /// <inheritdoc />
    protected override void FlyToward(IMobTarget? target, Vector3? goal, float deltaTime, ChunkManager chunks)
    {
        if (IsDying)
        {
            _dive = DivePhase.None;
            Fly(null, chasing: false, MoveFactor, deltaTime, chunks);
            return;
        }
        if (_dive != DivePhase.None)
        {
            FlyDive(target, deltaTime, chunks);
            return;
        }

        if (target == null && HeadsForPerch && goal is { } perch)
        {
            SetCircling(false);
            // Over the ledge first, then down onto it
            var off = new Vector2(perch.X - Position.X, perch.Z - Position.Z).Length();
            var over = off > 2f ? PterodactylConfig.LedgeApproachBlocks : BodyHeight * 0.5f;
            var braking = Math.Clamp(off / 5f, 0.25f, 1f);
            Fly(perch + new Vector3(0f, over, 0f), chasing: true, MoveFactor * braking, deltaTime, chunks);
            return;
        }

        // No ledge near enough: it stays up for another while
        if (WantsDown) StayUp(PterodactylConfig.StayUpSeconds);
        Wheel(target?.Eye, deltaTime, chunks);
    }

    // Round its circle, or in place where there is no room for one
    private void Wheel(Vector3? prey, float deltaTime, ChunkManager chunks)
    {
        _circleLeft -= deltaTime;
        _circleCheckIn -= deltaTime;
        if (_circleCheckIn <= 0f)
        {
            _circleCheckIn = PterodactylConfig.CircleCheckSeconds;
            CheckCircle(prey, chunks);
        }

        if (_circle is not { } circle)
        {
            SetCircling(false);
            Fly(Position, chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        var onIt = Vector3.Distance(Position, circle.PointAt(circle.AngleOf(Position))) < circle.Radius * 0.5f;
        SetCircling(onIt);
        Fly(circle.PointAt(circle.AngleOf(Position) + PterodactylConfig.CircleLeadRadians), chasing: true, MoveFactor,
            deltaTime, chunks);
        TickFlaps(deltaTime);
    }

    // Keeps the circle while the arc ahead is clear and it is not time to move on, or too far from its prey
    private void CheckCircle(Vector3? prey, ChunkManager chunks)
    {
        var clear = _circle is { } flown && IsArcClear(flown, chunks);
        var strayed = prey is { } eye && _circle is { } far
                      && Vector2.Distance(new Vector2(eye.X, eye.Z), new Vector2(far.Center.X, far.Center.Z)) > PterodactylConfig.DiveRangeBlocks;
        if (clear && !strayed && _circleLeft > 0f) return;

        for (var i = 0; i < PterodactylConfig.CircleTries; i++)
        {
            var angle = Roll(0f, MathF.Tau);
            var away = Roll(0f, PterodactylConfig.CircleWanderBlocks);
            var from = prey is { } over ? over with { Y = Position.Y } : Position;
            var center = from + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * away;
            // Ever smaller rings as the tries run out
            var radius = MathUtils.Lerp(PterodactylConfig.CircleMaxRadius, PterodactylConfig.CircleMinRadius,
                i / (float)(PterodactylConfig.CircleTries - 1));
            if (WingRoom.CircleAt(chunks, center, radius, HoverHeight) is not { } circle) continue;
            var joins = circle.PointAt(circle.AngleOf(Position) + PterodactylConfig.CircleLeadRadians);
            if (!WingRoom.Clear(chunks, Position, joins, PterodactylConfig.HalfExtent + 0.6f)) continue;
            _circle = circle;
            _circleLeft = Roll(PterodactylConfig.CircleMinSeconds, PterodactylConfig.CircleMaxSeconds);
            return;
        }
        if (!clear) _circle = null;
    }

    private bool IsArcClear(in WingCircle circle, ChunkManager chunks)
    {
        var at = circle.AngleOf(Position);
        for (var i = 1; i <= 3; i++)
            if (!WingRoom.ClearAt(chunks, circle.PointAt(at + i * PterodactylConfig.CircleLeadRadians * 0.6f),
                    PterodactylConfig.WingHalfSpan))
                return false;
        return true;
    }

    // A slow wingbeat now and then between long glides
    private void TickFlaps(float deltaTime)
    {
        _flapIn -= deltaTime;
        if (_flapIn > 0f || Animation.IsActionPlaying) return;
        _flapIn = Roll(PterodactylConfig.FlapMinSeconds, PterodactylConfig.FlapMaxSeconds);
        StartAttack(FlapAction);
    }

    private void SetCircling(bool circling)
    {
        if (circling == _circling) return;
        _circling = circling;
        RefreshGait();
    }

    /// <inheritdoc />
    protected override Vector3? ChoosePerchSpot(ChunkManager chunks) =>
        PerchSearch.Ledge(chunks, Position, PterodactylConfig.LedgeRangeBlocks, PterodactylConfig.LedgeSamples,
            PterodactylConfig.LedgeDropBlocks, PterodactylConfig.LedgeRoomBlocks,
            spot => WingRoom.Clear(chunks, Position, spot + new Vector3(0f, PterodactylConfig.LedgeApproachBlocks, 0f),
                PterodactylConfig.HalfExtent + 0.6f));

    // --- Its blow ---

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) =>
        Vector3.DistanceSquared(Position, ChestOf(eye)) <= PterodactylConfig.StrikeReach * PterodactylConfig.StrikeReach;

    /// <inheritdoc />
    public override int StrikeDamage => PterodactylConfig.StrikeDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => PterodactylConfig.StrikeKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => PterodactylConfig.StrikeKnockbackLift;

    // --- A client's mirror ---

    /// <inheritdoc />
    public override byte Posture =>
        (byte)(base.Posture | (IsDiving ? DivingBit : 0) | (_circling ? CirclingBit : 0));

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
        var changed = diving != _divingMirrored || circling != _circling;
        _divingMirrored = diving;
        _circling = circling;
        base.MirrorPosture((byte)(posture & FlyerBits));
        if (changed) RefreshGait();
    }
}
