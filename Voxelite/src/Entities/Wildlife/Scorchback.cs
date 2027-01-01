using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The scorchback of the Charred province: a plated beast of volcanic rock, neutral until hurt. Hurt, it curls
/// into a ball (its <c>curl</c> clip, then the <c>ball</c> pose as its locomotion pair) and stays one for
/// <see cref="WildlifeConfig.ScorchbackAngerSeconds"/> past its last sight of whoever it is after. A ball takes
/// only <see cref="WildlifeConfig.ScorchbackCurledDamageFactor"/> of a blow and never falls hurt. Curled it
/// either sits, rolls toward its target to get in range, or, once its health is down to
/// <see cref="WildlifeConfig.ScorchbackFleeHealthFraction"/>, rolls away; none of that deals damage. In range
/// with a clear line it winds up (the <c>launch</c> clip) and at the clip's <see cref="ReleaseEvent"/> throws
/// itself at the target: only that lunge, bouncing off the ground and the walls
/// (<see cref="RiggedMob.Tumble"/>), hurts what it hits (<see cref="IsRamming"/>, billed by the manager once per
/// victim, <see cref="TryClaimRamHit"/>). The state rides <see cref="Posture"/> to a client's mirror, which
/// spins by its velocity like the server's. Main thread only.
/// </summary>
public sealed class Scorchback : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/scorchback.json</c>).</summary>
    public const string EntityName = "scorchback";

    public const string LaunchClip = "launch";
    public const string CurlClip = "curl";
    public const string UncurlClip = "uncurl";
    public const string BaskClip = "bask";

    /// <summary>The held pose of the ball, its locomotion pair while curled.</summary>
    public const string BallClip = "ball";

    /// <summary>Timeline event on the launch clip at which the wound-up ball lets go.</summary>
    public const string ReleaseEvent = "release";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int LaunchAction = 0;
    private const int CurlAction = 1;
    private const int UncurlAction = 2;
    private const int BaskAction = 3;

    // How fast the spin of a ball that has stood up again eases back to upright
    private const float SpinSettleRate = 12f;

    /// <summary>What the scorchback is doing; the byte a mirror takes as its <see cref="Posture"/>.</summary>
    public enum Stance : byte
    {
        /// <summary>On its feet: wandering, basking, or standing up again.</summary>
        Standing = 0,

        /// <summary>A ball, sitting or rolling. Harmless.</summary>
        Curled = 1,

        /// <summary>A ball squatting before its lunge. Harmless.</summary>
        Winding = 2,

        /// <summary>A ball in its lunge: it hurts what it hits.</summary>
        Launched = 3,
    }

    private readonly HashSet<object> _rammed = [];
    private float _anger;
    private float _launchCooldown;
    private float _launchSeconds;
    private int _bounces;
    private Vector3 _aim;
    private float _aimDistance;
    private float _spin;
    private float _baskIn = Roll(WildlifeConfig.ScorchbackBaskMinSeconds, WildlifeConfig.ScorchbackBaskMaxSeconds);

    public Scorchback(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, WildlifeConfig.ScorchbackWalkSpeed, spawnIn)
    {
    }

    /// <summary>What it is doing right now.</summary>
    public Stance State { get; private set; }

    /// <summary>Whether it is rolled up (sitting, rolling, winding up or launched).</summary>
    public bool IsBall => State != Stance.Standing;

    /// <summary>Whether it is angry: it stays a ball and goes after whoever it reacts to.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <summary>Whether its health is low enough that it rolls away instead of lunging.</summary>
    public bool IsFleeing => Health <= MaxHealth * WildlifeConfig.ScorchbackFleeHealthFraction;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Scorchback;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WildlifeConfig.ScorchbackHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WildlifeConfig.ScorchbackHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.ScorchbackShoveSpeed;

    // A ball is built to bounce: no drop hurts it
    /// <inheritdoc />
    public override float SafeFallBlocks => IsBall ? float.PositiveInfinity : base.SafeFallBlocks;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.ScorchbackWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.ScorchbackJumpSpeed;

    /// <inheritdoc />
    public override string AttackClip => LaunchClip;

    /// <inheritdoc />
    protected override int AttackVariants => 4;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        CurlAction => CurlClip,
        UncurlAction => UncurlClip,
        BaskAction => BaskClip,
        _ => LaunchClip,
    };

    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(BaskClip);

    // A ball keeps deciding through its curl and its wind-up, and a hurt one breaks off its basking; standing up
    // again holds it until it is on its feet
    /// <inheritdoc />
    protected override bool ActsThroughAction => IsBall || Animation.IsPlaying(BaskClip);

    // It sleeps stretched out, never as a ball: an angry one curls up instead
    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsBall && !IsProvoked;

    // Rolling away it faces the way it rolls, and a launched ball the way it flies
    /// <inheritdoc />
    protected override bool FacesTarget => State != Stance.Launched && !(IsBall && IsFleeing);

    /// <inheritdoc />
    public override bool IsRamming => State == Stance.Launched && !IsDying;

    /// <inheritdoc />
    public override bool TryClaimRamHit(object victim) => IsRamming && _rammed.Add(victim);

    /// <inheritdoc />
    public override int StrikeDamage => WildlifeConfig.ScorchbackRamDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WildlifeConfig.ScorchbackKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => WildlifeConfig.ScorchbackKnockbackLift;

    /// <inheritdoc />
    public override byte Posture => (byte)State;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) =>
        SetStance(posture <= (byte)Stance.Launched ? (Stance)posture : Stance.Standing);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group
    /// names with idle, walk, bask, curl, ball and uncurl clips and a launch clip carrying the release event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "Scorchback", LaunchClip, ReleaseEvent);
        foreach (var clip in (string[])[BaskClip, CurlClip, BallClip, UncurlClip])
            EntityContract.RequireClip(type, "Scorchback", clip);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) => IsProvoked;

    // Its plates close over it: a ball takes only a share of a blow, never less than 1
    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from) =>
        IsBall && amount > 0
            ? Math.Max(1, (int)MathF.Round(amount * WildlifeConfig.ScorchbackCurledDamageFactor))
            : amount;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _anger = WildlifeConfig.ScorchbackAngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _anger = MathF.Max(0f, _anger - scaledDelta);
        _launchCooldown = MathF.Max(0f, _launchCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        // Its anger holds for as long as it can see whom it is after
        var sees = SeesTarget(EyePoint, target, chunks);
        if (sees) _anger = WildlifeConfig.ScorchbackAngerSeconds;
        _aim = toward;
        _aimDistance = dist;

        // Still getting up from its last curl, curling, winding up or in the air: nothing to decide
        if (State != Stance.Curled || Animation.IsPlaying(CurlClip)) return Vector3.Zero;
        if (IsFleeing) return -toward;
        if (dist > WildlifeConfig.ScorchbackLaunchRangeBlocks || !sees) return toward;
        if (_launchCooldown > 0f || !IsGrounded) return Vector3.Zero;

        StartAttack(LaunchAction);
        SetStance(Stance.Winding);
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        if (IsBall) return;
        _baskIn -= deltaTime;
        if (_baskIn > 0f || !IsGrounded || Animation.IsActionPlaying) return;
        _baskIn = Roll(WildlifeConfig.ScorchbackBaskMinSeconds, WildlifeConfig.ScorchbackBaskMaxSeconds);
        StartAttack(BaskAction);
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        // A dying ball falls open, one whose anger has run out stands up again, and an angry one on its feet
        // curls up, whether or not it can see who hurt it
        if (IsBall && IsDying) SetStance(Stance.Standing);
        if (State == Stance.Curled && !IsProvoked)
        {
            StartAttack(UncurlAction);
            SetStance(Stance.Standing);
        }
        else if (!IsBall && IsProvoked && !IsDying && !Animation.IsPlaying(UncurlClip))
        {
            Animation.CutAction();
            StartAttack(CurlAction);
            SetStance(Stance.Curled);
        }

        TickSpin(deltaTime);
        if (!IsBall)
        {
            base.Locomote(move, target, wander, deltaTime, chunks);
            return;
        }

        if (State == Stance.Winding) TickWindUp();
        if (State == Stance.Launched)
        {
            TickLunge(deltaTime, chunks);
            return;
        }

        // Curled with nobody in sight it sits where it is rather than roll off toward a wander point
        var drive = State == Stance.Curled && target != null ? move : Vector3.Zero;
        Tumble(drive, WildlifeConfig.ScorchbackRollSpeed * MoveFactor, WildlifeConfig.ScorchbackRollRestitution,
            WildlifeConfig.ScorchbackJumpSpeed, deltaTime, chunks);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        if (IsBall && IsDying) SetStance(Stance.Standing);
        TickSpin(deltaTime);
        base.AnimateMirror(deltaTime);
    }

    // The ball's roll, which no clip gives: a turn about its own center on top of the usual body language
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        var effect = base.ShapeEffect(feet);
        if (_spin == 0f) return effect;

        // Positive about the right axis tips the head backward, so rolling forward turns the other way
        var center = feet + new Vector3(0f, BodyHeight * 0.5f, 0f);
        return Matrix4x4.CreateTranslation(-center) * Matrix4x4.CreateFromAxisAngle(Right, -_spin)
               * Matrix4x4.CreateTranslation(center) * effect;
    }

    // The wind-up ends at its release event; a clip cut short (a death, a missing event) just leaves it curled
    private void TickWindUp()
    {
        if (Animation.ConsumeEvent(ReleaseEvent))
        {
            Launch();
            return;
        }
        if (!Animation.IsPlaying(LaunchClip)) SetStance(Stance.Curled);
    }

    // Throws the ball at where its target stood: fast enough to land there off one arc, within its speed band
    private void Launch()
    {
        var airtime = 2f * WildlifeConfig.ScorchbackLaunchLift / BodyMotion.Gravity;
        var speed = Math.Clamp(_aimDistance / airtime, WildlifeConfig.ScorchbackLaunchMinSpeed,
            WildlifeConfig.ScorchbackLaunchSpeed);
        var heading = _aim == Vector3.Zero ? Forward : _aim;
        SetVelocity(heading * speed + new Vector3(0f, WildlifeConfig.ScorchbackLaunchLift, 0f));
        IsGrounded = false;
        _rammed.Clear();
        _bounces = 0;
        _launchSeconds = 0f;
        SetStance(Stance.Launched);
    }

    // The lunge flies and bounces on its own until its bounces, its time or its speed run out
    private void TickLunge(float deltaTime, ChunkManager chunks)
    {
        if (Tumble(Vector3.Zero, 0f, WildlifeConfig.ScorchbackLaunchRestitution, 0f, deltaTime, chunks)) _bounces++;
        _launchSeconds += deltaTime;

        var velocity = Velocity;
        var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        if (speed > 0.5f) FaceYaw(YawOf(velocity), deltaTime);

        var spent = _bounces >= WildlifeConfig.ScorchbackLaunchMaxBounces
                    || _launchSeconds >= WildlifeConfig.ScorchbackLaunchSeconds
                    || (IsGrounded && speed < WildlifeConfig.ScorchbackLaunchEndSpeed);
        if (!spent) return;

        _launchCooldown = WildlifeConfig.ScorchbackLaunchCooldownSeconds;
        SetStance(Stance.Curled);
    }

    // A ball turns by the ground it covers along its facing; on its feet the turn eases back to upright
    private void TickSpin(float deltaTime)
    {
        if (IsBall)
        {
            var velocity = Velocity;
            var along = velocity.X * Forward.X + velocity.Z * Forward.Z;
            _spin = MathF.IEEERemainder(_spin + along / (BodyHeight * 0.5f) * deltaTime, MathF.Tau);
            return;
        }
        if (_spin == 0f) return;
        _spin = MathUtils.Damp(_spin, 0f, SpinSettleRate, deltaTime);
        if (MathF.Abs(_spin) < 0.01f) _spin = 0f;
    }

    // Changes the stance and, when that curls or uncurls it, the locomotion pair with it
    private void SetStance(Stance stance)
    {
        var wasBall = IsBall;
        State = stance;
        if (IsBall == wasBall) return;
        if (IsBall) Animation.SetGait(BallClip, BallClip, WildlifeConfig.ScorchbackRollSpeed);
        else Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, WildlifeConfig.ScorchbackWalkSpeed);
    }
}
