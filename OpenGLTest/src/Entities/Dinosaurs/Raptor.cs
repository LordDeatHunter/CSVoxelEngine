using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// The raptor: a feathered hunter two blocks tall that is only brave in a pack. It does what its pack's orders say
/// (<see cref="Brief"/>, from <c>Simulation.Dinosaurs.RaptorPacks</c>): creeps up on its prey (<see cref="StalkClip"/>), then
/// spreads round it, some holding its eyes and calling while others wait at its flanks, and one at a time crouches
/// (<see cref="CrouchClip"/>, the tell) and leaps from its <see cref="ReleaseEvent"/>, its body the blow
/// (<see cref="IsRamming"/>), and falls back again. Whoever comes within reach of any of them is bitten. The last one of a
/// pack runs from everybody and only bites when it is cornered. The stalk rides its <see cref="Posture"/> to a client; all
/// else is counted clips and velocity. Main thread only.
/// </summary>
public sealed class Raptor(EntityType type, Vector3 position, bool spawnIn = true)
    : Animal(type, position, RaptorConfig.WalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/raptor.json</c>).</summary>
    public const string EntityName = "raptor";

    public const string StalkClip = "stalk";
    public const string SprintClip = "run";
    public const string CallClip = "call";
    public const string CrouchClip = "crouch";
    public const string PounceClip = "pounce";
    public const string BiteClip = "bite";

    /// <summary>Timeline event on the bite clip at which the jaws close.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the crouch clip at which it springs.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>Timeline event on the call clip at which the call is heard.</summary>
    public const string CallEvent = "call";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int BiteAction = 0;
    private const int CrouchAction = 1;
    private const int PounceAction = 2;
    private const int CallAction = 3;

    private const byte StalkingBit = 1;

    // The trunk, the head on its reaching neck, the tail
    private static readonly BodyPart[] Boxes =
        [new(0f, 0f, 1.1f, 0.42f, 0.45f), new(1.05f, 0f, 1.65f, 0.32f, 0.35f), new(-1.1f, 0f, 1.15f, 0.3f, 0.25f)];

    private readonly HashSet<object> _struck = [];
    private PackOrder _order;
    private IMobTarget? _prey;
    private bool _stalking;
    private float _roused;
    private float _biteCooldown;
    private float _leapLeft;
    private float _retreating;
    private float _turnAge;
    private float _callIn = Roll(RaptorConfig.CallMinSeconds, RaptorConfig.CallMaxSeconds);
    private float _idleCallIn = Roll(RaptorConfig.IdleCallMinSeconds, RaptorConfig.IdleCallMaxSeconds);
    private bool _called;
    private bool _answering;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Raptor;

    /// <inheritdoc />
    protected override float BaseBodyHeight => RaptorConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => RaptorConfig.HalfExtent;

    /// <inheritdoc />
    protected override ReadOnlySpan<BodyPart> BodyBoxes => Boxes;

    /// <inheritdoc />
    public override float ShoveSpeed => RaptorConfig.ShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => RaptorConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => RaptorConfig.JumpSpeed;

    /// <inheritdoc />
    protected override string RunClip => SprintClip;

    /// <inheritdoc />
    protected override float RunSpeed => RaptorConfig.RunSpeed;

    /// <inheritdoc />
    protected override (string Clip, float Speed) WalkGait =>
        _stalking ? (StalkClip, RaptorConfig.StalkClipSpeed) : base.WalkGait;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => _pace / WalkSpeed;

    private float _pace = RaptorConfig.WalkSpeed;

    /// <inheritdoc />
    public override string AttackClip => BiteClip;

    /// <inheritdoc />
    protected override int AttackVariants => 4;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        CrouchAction => CrouchClip,
        PounceAction => PounceClip,
        CallAction => CallClip,
        _ => BiteClip,
    };

    /// <inheritdoc />
    public override float DeathSeconds => RaptorConfig.DeathSeconds;

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? ShrinkAway(feet) : base.ShapeEffect(feet);

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => IsRoused ? RaptorConfig.HuntRangeBlocks : RaptorConfig.NoticeRangeBlocks;

    /// <summary>Whether it is after somebody, or was a moment ago.</summary>
    public bool IsRoused => _roused > 0f;

    /// <summary>Seconds since it last leapt; a pack sends nobody in too soon after another.</summary>
    public float SinceLeap { get; private set; } = float.PositiveInfinity;

    /// <summary>Whether it could take its turn to leap.</summary>
    public bool IsReadyToLeap =>
        SinceLeap >= RaptorConfig.LeapCooldownSeconds && _retreating <= 0f && IsGrounded && !IsAsleep;

    /// <summary>Whether it still looks for the opening of the turn it was given.</summary>
    public bool HasTurn => _order.Role == PackRole.Leap && IsReadyToLeap && _turnAge < RaptorConfig.LeapPatienceSeconds;

    /// <summary>Whether it was hurt since the pack last looked.</summary>
    public bool WasHurt { get; private set; }

    /// <summary>How long its pack has crept up on its prey, kept by the pack; without end once the hunt is open.</summary>
    public float StalkedFor { get; set; }

    /// <summary>Its part in the hunt after <paramref name="prey"/> (null while the pack hunts nobody).</summary>
    public void Brief(in PackOrder order, IMobTarget? prey)
    {
        if (order.Role != _order.Role) _turnAge = 0f;
        // A turn that found no opening counts as one: the next is somebody else's
        if (_order.Role == PackRole.Leap && order.Role != PackRole.Leap && _turnAge >= RaptorConfig.LeapPatienceSeconds)
            SinceLeap = RaptorConfig.LeapCooldownSeconds * 0.5f;
        _order = order;
        _prey = prey;
        WasHurt = false;
        if (prey == null) return;
        _roused = RaptorConfig.RousedSeconds;
        WakeUp();
    }

    /// <summary>Whether it called on its own account since the last take, which its pack answers.</summary>
    public bool TakeCalled()
    {
        var called = _called;
        _called = false;
        return called;
    }

    /// <summary>A packmate called: it answers in a moment.</summary>
    public void Answer()
    {
        _answering = true;
        _callIn = _idleCallIn = Roll(RaptorConfig.AnswerMinSeconds, RaptorConfig.AnswerMaxSeconds);
    }

    /// <summary>Throws, naming the model file, unless the model has the raptor's groups and clips, the impact event on its
    /// bite, the release on its crouch and the call on its call.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "Raptor", BiteClip, ImpactEvent);
        foreach (var clip in (string[])[StalkClip, SprintClip, PounceClip, SleepClip])
            EntityContract.RequireClip(type, "Raptor", clip);
        EntityContract.RequireEvent(type, "Raptor", EntityContract.RequireClip(type, "Raptor", CrouchClip), ReleaseEvent);
        EntityContract.RequireEvent(type, "Raptor", EntityContract.RequireClip(type, "Raptor", CallClip), CallEvent);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        IsRoused || NearestThreatSquared(targets) <= RaptorConfig.NoticeRangeBlocks * RaptorConfig.NoticeRangeBlocks;

    /// <inheritdoc />
    public override IMobTarget? Quarry => _prey;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsRoused;

    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(CallClip);

    // Holding somebody's eyes it faces them; on its way anywhere else it looks where it runs
    /// <inheritdoc />
    protected override bool FacesTarget => _facing;

    private bool _facing = true;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0) return;
        WasHurt = true;
        _roused = RaptorConfig.RousedSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _biteCooldown = MathF.Max(0f, _biteCooldown - scaledDelta);
        _leapLeft = MathF.Max(0f, _leapLeft - scaledDelta);
        _retreating = MathF.Max(0f, _retreating - scaledDelta);
        _roused = MathF.Max(0f, _roused - scaledDelta);
        _callIn -= scaledDelta;
        SinceLeap += scaledDelta;
        if (_order.Role == PackRole.Leap) _turnAge += scaledDelta;
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (Animation.ConsumeEvent(CallEvent)) Voice(SfxLibrary.RaptorCallGroup);
        if (Animation.ConsumeEvent(ReleaseEvent) && target != null && !IsDying) Leap(target);
        if (target != null) return;
        // With nobody about it strolls upright
        SetPace(RaptorConfig.WalkSpeed, stalking: false);
        _facing = true;
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        _facing = true;
        if (_leapLeft > 0f && !IsGrounded) return Vector3.Zero;

        if (_biteCooldown <= 0f && IsGrounded && StrikeReaches(target.Eye))
        {
            _biteCooldown = RaptorConfig.BiteCooldownSeconds;
            StartAttack(BiteAction);
            return Vector3.Zero;
        }

        if (_order.Role == PackRole.Alone || _retreating > 0f)
        {
            _facing = false;
            SetPace(RaptorConfig.RunSpeed, stalking: false);
            return AwayFrom(toward);
        }

        if (!_order.Open)
        {
            SetPace(RaptorConfig.StalkSpeed, stalking: true);
            return dist > RaptorConfig.RingBlocks ? toward : Vector3.Zero;
        }

        return _order.Role == PackRole.Leap ? SeekOpening(dist, toward, chunks, target) : KeepRing(dist, toward);
    }

    // Its turn: into range with a clear line, then the crouch
    private Vector3 SeekOpening(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        SetPace(dist > RaptorConfig.LeapMaxBlocks ? RaptorConfig.RunSpeed : RaptorConfig.ProwlSpeed, stalking: false);
        if (dist < RaptorConfig.LeapMinBlocks) return AwayFrom(toward);
        if (dist > RaptorConfig.LeapMaxBlocks || !IsGrounded || !SeesTarget(EyePoint, target, chunks)) return toward;
        StartAttack(CrouchAction);
        return Vector3.Zero;
    }

    // Round the ring to its own place, never through the prey, then it stands and watches
    private Vector3 KeepRing(float dist, Vector3 toward)
    {
        var outward = -toward;
        var off = MathF.IEEERemainder(_order.Bearing - MathF.Atan2(outward.Z, outward.X), MathF.Tau);
        var along = off * RaptorConfig.RingBlocks;
        var gap = dist - RaptorConfig.RingBlocks;
        if (MathF.Abs(along) <= RaptorConfig.RingSlackBlocks && MathF.Abs(gap) <= RaptorConfig.RingSlackBlocks)
        {
            if (_order.Role == PackRole.Hold || _answering) TryCall();
            return Vector3.Zero;
        }

        _facing = false;
        SetPace(gap > RaptorConfig.RingBlocks ? RaptorConfig.RunSpeed : RaptorConfig.ProwlSpeed, stalking: false);
        var round = new Vector3(-outward.Z, 0f, outward.X) * Math.Clamp(along / 2f, -1f, 1f);
        var move = round + toward * Math.Clamp(gap / 2f, -1f, 1f);
        return move.LengthSquared() > 1e-4f ? Vector3.Normalize(move) : Vector3.Zero;
    }

    private void TryCall()
    {
        if (_callIn > 0f || Animation.IsActionPlaying) return;
        _callIn = Roll(RaptorConfig.CallMinSeconds, RaptorConfig.CallMaxSeconds);
        // An answer is not answered again
        _called = !_answering;
        _answering = false;
        StartAttack(CallAction);
    }

    // The spring: far enough to come down on them, its body the blow while it flies
    private void Leap(IMobTarget target)
    {
        var to = new Vector3(target.Eye.X - Position.X, 0f, target.Eye.Z - Position.Z);
        var flat = to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : FacingDirection;
        FaceAt(flat);
        SetVelocity(flat * RaptorConfig.LeapSpeed + new Vector3(0f, RaptorConfig.LeapLift, 0f));
        StartAttack(PounceAction);
        _struck.Clear();
        _leapLeft = RaptorConfig.LeapSeconds;
        _retreating = RaptorConfig.LeapSeconds + RaptorConfig.RetreatSeconds;
        SinceLeap = 0f;
    }

    private void FaceAt(Vector3 direction) => Facing = YawOf(direction);

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        _idleCallIn -= deltaTime;
        if (_idleCallIn > 0f || !IsGrounded || Animation.IsActionPlaying) return;
        _idleCallIn = Roll(RaptorConfig.IdleCallMinSeconds, RaptorConfig.IdleCallMaxSeconds);
        _called = !_answering;
        _answering = false;
        StartAttack(CallAction);
    }

    private void SetPace(float pace, bool stalking)
    {
        _pace = pace;
        SetStalking(stalking);
    }

    private void SetStalking(bool stalking)
    {
        if (stalking == _stalking) return;
        _stalking = stalking;
        if (!IsRunning && !IsAsleep) ApplyAwakeGait(EntityAnimator.GaitBlendSeconds);
    }

    /// <inheritdoc />
    public override byte Posture => _stalking ? StalkingBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => SetStalking((posture & StalkingBit) != 0);

    /// <inheritdoc />
    public override byte PostureShowing(string clip) => clip == StalkClip ? StalkingBit : (byte)0;

    /// <inheritdoc />
    public override bool IsRamming => _leapLeft > 0f && !IsDying;

    // One leap strikes each body once
    /// <inheritdoc />
    public override bool TryClaimRamHit(object victim) => _struck.Add(victim);

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) =>
        MobTargets.InMeleeReach(Position, eye, RaptorConfig.BiteReach)
        && Vector3.Dot(FacingDirection, eye - Position) > 0f;

    /// <inheritdoc />
    public override int StrikeDamage => IsRamming ? RaptorConfig.LeapDamage : RaptorConfig.BiteDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        IsRamming ? RaptorConfig.LeapKnockbackSpeed : RaptorConfig.BiteKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => IsRamming ? RaptorConfig.LeapKnockbackLift : 0f;
}
