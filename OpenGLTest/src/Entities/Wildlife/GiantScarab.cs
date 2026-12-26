using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Rendering;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The giant scarab: the armored beetle of the desert's caves, which also walks the sand at night. Hostile: it goes
/// for whoever it notices within <see cref="GiantScarabConfig.NoticeRangeBlocks"/>. Up close it snaps its jaws (the
/// blow at its <see cref="SnapClip"/>'s <see cref="ImpactEvent"/>). From a few blocks off it charges: a tell first
/// (<see cref="WindupClip"/>: the horn goes down and the forelegs scrape), then at the clip's
/// <see cref="ReleaseEvent"/> a straight run along the way it faced, which it cannot steer. Its body is the blow
/// while it runs (<see cref="IsRamming"/>): whoever it touches is hurt and thrown back. A charge that touches no
/// player leaves it winded (<see cref="IsWinded"/>, the <see cref="DazeClip"/>). Its shell turns most of a blow that
/// comes from its front (<see cref="ScaleDamage"/>); from behind, from the side, from below its feet or while it is
/// winded it has no such cover. One caught under the open sky by the morning digs in (<see cref="BurrowClip"/>) and
/// is gone (<see cref="HasStrayed"/>); one a sandworm called stays until the worm is gone (<see cref="Dismiss"/>). Every state a client needs rides the attack count: the tell, the snap, the daze
/// and the burrow are counted clips, and the charge is its run gait. Main thread only.
/// </summary>
public sealed class GiantScarab(EntityType type, Vector3 position, bool spawnIn = true)
    : Animal(type, position, GiantScarabConfig.WalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/giant_scarab.json</c>).</summary>
    public const string EntityName = "giant_scarab";

    public const string SnapClip = "snap";
    public const string WindupClip = "windup";
    public const string DazeClip = "daze";
    public const string BurrowClip = "burrow";
    public const string ChargeClip = "run";

    /// <summary>Timeline event on the snap clip at which the jaws close.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the windup clip at which the charge starts.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>The groups its clips key: the body, the head with its jaws, and six two-jointed legs.</summary>
    private static readonly string[] Parts =
    [
        "Torso", "Head", "JawR", "JawL",
        "LegFR", "LegFL", "LegMR", "LegML", "LegBR", "LegBL",
        "ShinFR", "ShinFL", "ShinMR", "ShinML", "ShinBR", "ShinBL",
    ];

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int SnapAction = 0;
    private const int WindupAction = 1;
    private const int DazeAction = 2;
    internal const int BurrowAction = 3;

    private readonly HashSet<object> _rammed = [];
    private readonly float _burrowSeconds = EntityContract.RequireClip(type, "GiantScarab", BurrowClip).Length;
    private float _snapCooldown;
    private float _chargeCooldown = GiantScarabConfig.FirstChargeDelaySeconds;
    private bool _charging;
    private bool _chargeLanded;
    private Vector3 _chargeDirection;
    private float _chargeLeft;
    private float _chargeAge;
    private float _hurtLeft;
    private bool _burrowing;
    private float _burrowTime;
    private float _skyCheckIn;
    private bool _dismissed;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.GiantScarab;

    /// <summary>Whether a sandworm called it out of the sand (<c>ScarabBrood</c>): it stays by day until its worm is gone,
    /// is never saved and drops nothing. Authoritative side; a mirror never tells.</summary>
    public bool IsSummoned { get; init; }

    /// <summary>Its worm is dead or gone: it digs in as soon as it can.</summary>
    public void Dismiss() => _dismissed = true;

    /// <summary>Whether it is running its charge right now.</summary>
    public bool IsCharging => _charging;

    /// <summary>Whether it stands winded after a charge that found nobody: it neither moves nor attacks, and its
    /// shell covers nothing.</summary>
    public bool IsWinded => Animation.IsPlaying(DazeClip);

    /// <summary>Whether it is digging itself in, or already under the ground.</summary>
    public bool IsBurrowing => _burrowing;

    /// <inheritdoc />
    public override bool HasStrayed => _burrowing && _burrowTime >= _burrowSeconds;

    /// <inheritdoc />
    public override bool ShowsHealthbar => !_burrowing;

    /// <inheritdoc />
    public override float DeathSeconds => GiantScarabConfig.DeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GiantScarabConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GiantScarabConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => GiantScarabConfig.ShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => GiantScarabConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => GiantScarabConfig.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => _charging ? RunSpeed / WalkSpeed : 1f;

    /// <inheritdoc />
    protected override string RunClip => ChargeClip;

    /// <inheritdoc />
    protected override float RunSpeed => GiantScarabConfig.ChargeSpeed;

    // The charge is one straight line: it does not turn after its target, nor round lava
    /// <inheritdoc />
    protected override bool FacesTarget => !_charging;

    /// <inheritdoc />
    protected override bool IsCommitted => _charging;

    /// <inheritdoc />
    public override string AttackClip => SnapClip;

    /// <inheritdoc />
    protected override int AttackVariants => 4;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        WindupAction => WindupClip,
        DazeAction => DazeClip,
        BurrowAction => BurrowClip,
        _ => SnapClip,
    };

    // The burrow is known to a mirror the moment its clip starts
    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        if (variant != BurrowAction) return;
        _burrowing = true;
        _burrowTime = 0f;
    }

    /// <summary>Throws, naming the model file, unless the model has the scarab's groups, its gaits, its daze and
    /// burrow clips, a snap carrying the impact event and a windup carrying the release.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "GiantScarab", Parts);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, EntityAnimator.WalkClip, ChargeClip, DazeClip, BurrowClip])
            EntityContract.RequireClip(type, "GiantScarab", clip);
        EntityContract.RequireEvent(type, "GiantScarab", EntityContract.RequireClip(type, "GiantScarab", SnapClip), ImpactEvent);
        EntityContract.RequireEvent(type, "GiantScarab", EntityContract.RequireClip(type, "GiantScarab", WindupClip), ReleaseEvent);
    }

    /// <summary>Whether a blow from <paramref name="from"/> meets the shell: it comes from within
    /// <see cref="GiantScarabConfig.ShellHalfAngleDegrees"/> of its front and not from below its feet, and the scarab
    /// is not winded.</summary>
    public bool ShellCovers(Vector3 from) =>
        !IsWinded && from.Y >= Feet.Y
        && MobGuard.FromFront(Position, FacingDirection, from, GiantScarabConfig.ShellHalfAngleDegrees);

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        var scaled = base.ScaleDamage(amount, from);
        if (IsWinded) return (int)MathF.Round(scaled * GiantScarabConfig.WindedDamageFactor);
        return ShellCovers(from) ? Math.Max(1, (int)MathF.Round(scaled * GiantScarabConfig.ShellFrontShare)) : scaled;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _hurtLeft = GiantScarabConfig.HurtMemorySeconds;
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        !_burrowing
        && (_hurtLeft > 0f
            || NearestThreatSquared(targets) <= GiantScarabConfig.NoticeRangeBlocks * GiantScarabConfig.NoticeRangeBlocks);

    /// <summary>Whether a scarab standing in sun light <paramref name="skyLight"/> (0..15) at night factor
    /// <paramref name="night"/> must leave the surface: the morning has come and it is under the open sky.</summary>
    public static bool MustLeave(float night, int skyLight) =>
        night <= GiantScarabConfig.LeaveNightFactor && skyLight >= GiantScarabConfig.OpenSkyLight;

    // By morning a scarab under the open sky digs in, unless somebody is fighting it; a summoned one goes by its worm
    /// <inheritdoc />
    public override void FeelHour(float night, float deltaTime, ChunkManager chunks)
    {
        _skyCheckIn -= deltaTime;
        if (_skyCheckIn > 0f) return;
        _skyCheckIn = GiantScarabConfig.SkyCheckSeconds;
        if (_burrowing || IsDying || _charging || !IsGrounded || Animation.IsActionPlaying) return;
        if (IsSummoned)
        {
            if (_dismissed) StartAttack(BurrowAction);
            return;
        }
        if (_hurtLeft > 0f) return;
        var skyLight = (int)MathF.Round(EntityLight.Sample(chunks, Position).Sun * 15f);
        if (MustLeave(night, skyLight)) StartAttack(BurrowAction);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _snapCooldown = MathF.Max(0f, _snapCooldown - scaledDelta);
        _chargeCooldown = MathF.Max(0f, _chargeCooldown - scaledDelta);
        _hurtLeft = MathF.Max(0f, _hurtLeft - scaledDelta);
    }

    // The tell ends in the charge whether or not its target is still there to see
    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (!Animation.ConsumeEvent(ReleaseEvent) || IsDying) return;
        _charging = true;
        _chargeLanded = false;
        _chargeDirection = FacingDirection;
        _chargeLeft = GiantScarabConfig.ChargeSeconds;
        _chargeAge = 0f;
        _rammed.Clear();
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_charging) return _chargeDirection;
        if (StrikeReaches(target.Eye))
        {
            if (_snapCooldown > 0f) return Vector3.Zero;
            StartAttack(SnapAction);
            _snapCooldown = GiantScarabConfig.SnapCooldownSeconds;
            return Vector3.Zero;
        }

        if (_chargeCooldown > 0f || !IsGrounded || dist < GiantScarabConfig.ChargeMinRangeBlocks
            || dist > GiantScarabConfig.ChargeMaxRangeBlocks || !SeesTarget(EyePoint, target, chunks))
            return toward;

        StartAttack(WindupAction);
        _chargeCooldown = GiantScarabConfig.ChargeCooldownMaxSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (_burrowing)
        {
            _burrowTime += deltaTime;
            base.Locomote(Vector3.Zero, null, null, deltaTime, chunks);
            return;
        }

        if (!_charging || IsDying)
        {
            _charging = false;
            base.Locomote(move, target, wander, deltaTime, chunks);
            return;
        }

        _chargeAge += deltaTime;
        _chargeLeft -= deltaTime;
        FaceYaw(YawOf(_chargeDirection), deltaTime);
        base.Locomote(_chargeDirection, null, null, deltaTime, chunks);

        var velocity = Velocity;
        var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        var stalled = _chargeAge > GiantScarabConfig.ChargeStallGraceSeconds
                      && speed < GiantScarabConfig.ChargeSpeed * GiantScarabConfig.ChargeStallFraction;
        if (!_chargeLanded && _chargeLeft > 0f && !stalled) return;

        _charging = false;
        _chargeCooldown = Roll(GiantScarabConfig.ChargeCooldownMinSeconds, GiantScarabConfig.ChargeCooldownMaxSeconds);
        if (!_chargeLanded) StartAttack(DazeAction);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        if (_burrowing) _burrowTime += deltaTime;
        base.AnimateMirror(deltaTime);
    }

    // Dug in it is under the ground: nothing of it shows, its fade included. Its death is its own clip (thrown
    // onto its back), so the shared fall backward is left out and only the last shrink kept.
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        if (HasStrayed) return Scaled(feet, 0.001f);
        if (!IsDying) return base.ShapeEffect(feet);
        return Scaled(feet, MathF.Max(0.001f, 1f - MathUtils.EaseInCubic(MathUtils.InverseLerp(0.8f, 1f, DeathProgress))));
    }

    private static Matrix4x4 Scaled(Vector3 feet, float scale) =>
        Matrix4x4.CreateTranslation(-feet) * Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(feet);

    /// <inheritdoc />
    public override bool IsRamming => _charging && !IsDying;

    // Each body is thrown once per charge; touching a player is what makes the charge a hit
    /// <inheritdoc />
    public override bool TryClaimRamHit(object victim)
    {
        if (!_rammed.Add(victim)) return false;
        if (victim is IMobTarget) _chargeLanded = true;
        return true;
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, GiantScarabConfig.SnapReach);

    /// <inheritdoc />
    public override int StrikeDamage => _charging ? GiantScarabConfig.ChargeDamage : GiantScarabConfig.SnapDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        _charging ? GiantScarabConfig.ChargeKnockbackSpeed : GiantScarabConfig.SnapKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift =>
        _charging ? GiantScarabConfig.ChargeKnockbackLift : GiantScarabConfig.SnapKnockbackLift;
}
