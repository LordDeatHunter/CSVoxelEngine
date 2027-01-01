using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The bears, each with its own <see cref="BearTuning"/>: the forest's brown bear and the cold lands' polar bear. Neutral:
/// one forages and minds nobody at a distance. Whoever comes within <see cref="BearTuning.NoticeRangeBlocks"/> turns it
/// hostile: it rears up and roars once (the <c>warn</c> clip) and goes for them; a blow turns it at once. It runs them down, <b>swipes</b> up close (<c>swipe</c>'s impact) and now and then rears up and <b>slams</b>
/// both forepaws into the ground in front of it (<c>slam</c>'s impact, <see cref="InSlam"/>), which a step aside or a jump
/// clears. Its anger outlasts its last sight of them by <see cref="BearTuning.AngerSeconds"/>. The manager bills the
/// blows; the attack count replays the clips on a client's mirror, whose own clip event raises the slam's show
/// (<see cref="TryTakeSlamLanded"/>). Main thread only.
/// </summary>
public sealed class Bear : Animal
{
    /// <summary>The entity file names (<c>assets/data/entities/brown_bear.json</c>, <c>polar_bear.json</c>).</summary>
    public const string BrownName = "brown_bear";
    public const string PolarName = "polar_bear";

    public const string SwipeClip = "swipe";
    public const string SlamClip = "slam";
    public const string WarnClip = "warn";
    public const string ForageClip = "forage";
    public const string SprintClip = "run";

    /// <summary>Timeline event on the swipe and slam clips at which the blow lands.</summary>
    public const string ImpactEvent = "impact";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int SwipeAction = 0;
    private const int SlamAction = 1;
    private const int WarnAction = 2;
    private const int ForageAction = 3;

    private readonly WildlifeKind _kind;
    private readonly BearTuning _tuning;
    private readonly Grudge _grudge = new();
    private float _anger;
    private bool _crowded;
    private bool _charging;
    private float _swipeCooldown;
    private float _slamCooldown;
    private Vector3 _slamPoint;
    private Vector3? _slamLanded;
    private float _forageIn = Roll(BearConfig.ForageMinSeconds, BearConfig.ForageMaxSeconds);

    /// <summary>A bear of <paramref name="kind"/> with its body center at <paramref name="position"/>.</summary>
    public Bear(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
        : base(type, position, TuningOf(kind).WalkSpeed, spawnIn)
    {
        _kind = kind;
        _tuning = TuningOf(kind);
    }

    /// <summary>The numbers of <paramref name="kind"/> (<see cref="BearConfig"/>).</summary>
    public static BearTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.BrownBear => BearConfig.Brown,
        WildlifeKind.PolarBear => BearConfig.Polar,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a bear"),
    };

    /// <summary>Whether it is after somebody: one who hurt it or came too near.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => _kind;

    /// <inheritdoc />
    protected override float BaseBodyHeight => _tuning.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => _tuning.HalfExtent;

    /// <inheritdoc />
    protected override ReadOnlySpan<BodyPart> BodyBoxes => _tuning.Boxes;

    /// <inheritdoc />
    public override float ShoveSpeed => BearConfig.ShoveSpeed;

    /// <inheritdoc />
    public override float DeathSeconds => BearConfig.DeathSeconds;

    /// <inheritdoc />
    protected override float WalkSpeed => _tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => BearConfig.JumpSpeed;

    /// <inheritdoc />
    protected override string RunClip => SprintClip;

    /// <inheritdoc />
    protected override float RunSpeed => _tuning.RunSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsProvoked && _charging ? RunSpeed / WalkSpeed : 1f;

    // Committed to a slam it no longer turns after its target: the paws come down where the wind-up aimed them
    /// <inheritdoc />
    protected override bool FacesTarget => !Animation.IsPlaying(SlamClip);

    /// <inheritdoc />
    public override string AttackClip => SwipeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 4;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        SlamAction => SlamClip,
        WarnAction => WarnClip,
        ForageAction => ForageClip,
        _ => SwipeClip,
    };

    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) => variant == SlamAction ? BearConfig.SlamWindupFactor : 1f;

    // Only its foraging is a habit it drops; the roar and the blows play out
    /// <inheritdoc />
    protected override bool ActsThroughAction => Animation.IsPlaying(ForageClip);

    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(ForageClip);

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked && !_crowded;

    /// <inheritdoc />
    public override IMobTarget? Quarry => IsProvoked ? _grudge.Against : null;

    private bool IsSlamming => CurrentVariant == SlamAction;

    /// <inheritdoc />
    public override int StrikeDamage => IsSlamming ? _tuning.SlamDamage : _tuning.SwipeDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        IsSlamming ? BearConfig.SlamKnockbackSpeed : BearConfig.SwipeKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift =>
        IsSlamming ? BearConfig.SlamKnockbackLift : BearConfig.SwipeKnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => IsSlamming
        ? InSlam(_slamPoint, eye)
        : MobTargets.InMeleeReach(Position, eye, _tuning.SwipeReach);

    /// <summary>Whether a slam that struck the ground at <paramref name="point"/> hits a player whose eye is at
    /// <paramref name="eye"/>: within <see cref="BearConfig.SlamRadiusBlocks"/> of it, their feet within
    /// <see cref="BearConfig.SlamHeightBlocks"/> of that ground.</summary>
    public static bool InSlam(Vector3 point, Vector3 eye) =>
        MobTargets.InShockwave(point, eye, BearConfig.SlamRadiusBlocks, BearConfig.SlamHeightBlocks);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names with
    /// idle, walk, run, forage and warn clips, and swipe and slam clips carrying the impact event.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Bear";
        EntityContract.RequireHumanoid(type, kind, SwipeClip, ImpactEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, SlamClip), ImpactEvent);
        foreach (var clip in (string[])[SprintClip, ForageClip, WarnClip])
            EntityContract.RequireClip(type, kind, clip);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        _crowded = NearestThreatSquared(targets) <= _tuning.NoticeRangeBlocks * _tuning.NoticeRangeBlocks;
        if (IsProvoked) _grudge.Settle(targets);
        return IsProvoked || _crowded;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) Provoke();
    }

    /// <inheritdoc />
    protected override void OnWronged(Vector3 from)
    {
        _grudge.Note(from);
        Provoke();
    }

    private void Provoke()
    {
        if (!IsProvoked) _slamCooldown = MathF.Max(_slamCooldown, BearConfig.SlamOpeningSeconds);
        _anger = _tuning.AngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _swipeCooldown = MathF.Max(0f, _swipeCooldown - scaledDelta);
        _slamCooldown = MathF.Max(0f, _slamCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
        if (!IsProvoked) _grudge.Drop();
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        _charging = false;
        // Somebody it cannot hurt (creative, flying) is only watched, and its anger runs out
        if (target.IsImmune) return Vector3.Zero;
        if (!IsProvoked)
        {
            if (dist > _tuning.NoticeRangeBlocks) return Vector3.Zero;
            _grudge.Hold(target);
            Provoke();
            StartAttack(WarnAction);
            return Vector3.Zero;
        }

        if (dist <= BearConfig.GiveUpBlocks && SeesTarget(EyePoint, target, chunks)) _anger = _tuning.AngerSeconds;

        if (dist <= BearConfig.SlamTriggerReach && _slamCooldown <= 0f && IsGrounded)
        {
            StartAttack(SlamAction);
            _slamCooldown = _tuning.SlamCooldownSeconds;
            // A swipe never follows a slam at once
            _swipeCooldown = MathF.Max(_swipeCooldown, _tuning.SwipeCooldownSeconds);
            return Vector3.Zero;
        }

        if (MobTargets.InMeleeReach(Position, target.Eye, _tuning.SwipeReach))
        {
            if (_swipeCooldown > 0f) return Vector3.Zero;
            StartAttack(SwipeAction);
            _swipeCooldown = _tuning.SwipeCooldownSeconds;
            return Vector3.Zero;
        }

        _charging = dist > BearConfig.RunBeyondBlocks;
        return toward;
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        _forageIn -= deltaTime;
        if (_forageIn > 0f || IsProvoked || !IsGrounded || Animation.IsActionPlaying) return;
        _forageIn = Roll(BearConfig.ForageMinSeconds, BearConfig.ForageMaxSeconds);
        StartAttack(ForageAction);
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        if (variant == SlamAction) _slamPoint = Feet + FacingDirection * BearConfig.SlamForwardBlocks;
    }

    /// <inheritdoc />
    public override bool TryTakeStrike()
    {
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        NoteSlam();
        return true;
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        // A mirror's blows are the server's; its own clip event only raises the show
        if (Animation.ConsumeEvent(ImpactEvent)) NoteSlam();
    }

    private void NoteSlam()
    {
        if (IsSlamming) _slamLanded = _slamPoint;
    }

    /// <summary>True once per slam, when its paws struck the ground at <paramref name="at"/>, on the authoritative world
    /// and on a client's mirror alike: the looks throw up the ground and shake the view there.</summary>
    public bool TryTakeSlamLanded(out Vector3 at)
    {
        at = _slamLanded ?? default;
        if (_slamLanded == null) return false;
        _slamLanded = null;
        return true;
    }

    // Its own death clip lays it on its side
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? ShrinkAway(feet) : base.ShapeEffect(feet);
}
