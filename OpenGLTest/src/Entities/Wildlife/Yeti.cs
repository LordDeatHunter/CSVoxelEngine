using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The yeti: the frost lands' three-meter brute (<c>yeti.json</c>, <see cref="YetiConfig"/>). It notices whoever comes
/// within <see cref="YetiConfig.NoticeRangeBlocks"/>, roars once, then hunts them: a loping run to close in, a heavy
/// <b>swipe</b> up close (<c>swipe</c>'s impact), a two-fisted <b>slam</b> whose shock ring hurts and throws everybody
/// on the ground near the point it struck (<c>melee</c>'s impact, the wind-up stretched as the telegraph;
/// <see cref="SlamMark"/> is its ground mark), a <b>boulder</b> lobbed at whoever keeps their distance (<c>throw</c>'s
/// release, <see cref="TryTakeBoulder"/>) and a <b>roar</b> that builds the cold gauge of everybody near
/// (<c>roar</c>'s roar event, <see cref="TryTakeRoar"/>). The manager bills all of it; the attack count's variant
/// replays the clips on a client's mirror, whose own clip events raise the same shows (<see cref="TryTakeSlamLanded"/>,
/// <see cref="TryTakeRoarShown"/>). Main thread only.
/// </summary>
public sealed class Yeti(EntityType type, Vector3 position, bool spawnIn = true)
    : Animal(type, position, YetiConfig.WalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/yeti.json</c>).</summary>
    public const string EntityName = "yeti";

    /// <summary>The item its boulder flies as (<c>assets/data/items/frost_boulder.json</c>).</summary>
    public const string BoulderItemName = "frost_boulder";

    public const string SwipeClip = "swipe";
    public const string SlamClip = "melee";
    public const string ThrowClip = "throw";
    public const string RoarClip = "roar";
    public const string SprintClip = "run";

    /// <summary>Timeline event on the swipe and slam clips at which the blow lands.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the throw clip at which the boulder leaves the hands.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>Timeline event on the roar clip at which the cold breaks over everybody near.</summary>
    public const string RoarEvent = "roar";

    /// <summary>The counted action clips (<see cref="RealmMob.StartAttack(int)"/>), which a client's mirror replays by
    /// this index.</summary>
    public const int SwipeAction = 0;
    public const int SlamAction = 1;
    public const int ThrowAction = 2;
    public const int RoarAction = 3;

    private float _anger;
    private bool _roared;
    private float _swipeCooldown;
    private float _slamCooldown;
    private float _throwCooldown = YetiConfig.ThrowCooldownSeconds * 0.4f;
    private float _roarCooldown;
    private Vector3 _slamPoint;
    private Vector3 _aim;
    private bool _slamming;
    private float _slamWindupLeft;
    private float _slamWindupSeconds;
    private float _ringLeft;
    private Vector3? _slamLanded;
    private bool _roarShown;

    /// <summary>Whether it is after somebody: a player it noticed or one that hurt it.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <summary>Where the slam now winding up will strike, or the last one struck: the ground
    /// <see cref="YetiConfig.SlamForwardBlocks"/> in front of it when the wind-up began.</summary>
    public Vector3 SlamPoint => _slamPoint;

    /// <summary>How far the slam's wind-up has run, 0 (just begun) to 1 (the fists land); null while none winds up.
    /// Counted on a client's mirror as here, from the moment its clip starts.</summary>
    public float? SlamWindup01 =>
        _slamWindupLeft > 0f && _slamWindupSeconds > 0f ? 1f - _slamWindupLeft / _slamWindupSeconds : null;

    /// <summary>How far the shock ring of the slam that just landed has run out, 0 (at the fists) to 1 (spent at
    /// <see cref="YetiConfig.SlamRadiusBlocks"/>); null when none runs.</summary>
    public float? SlamRing01 => _ringLeft > 0f ? 1f - _ringLeft / YetiConfig.SlamRingSeconds : null;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Yeti;

    /// <inheritdoc />
    protected override float BaseBodyHeight => YetiConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => YetiConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => YetiConfig.ShoveSpeed;

    /// <inheritdoc />
    public override float DeathSeconds => YetiConfig.DeathSeconds;

    /// <inheritdoc />
    protected override float WalkSpeed => YetiConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => YetiConfig.JumpSpeed;

    /// <inheritdoc />
    protected override string RunClip => SprintClip;

    /// <inheritdoc />
    protected override float RunSpeed => YetiConfig.RunSpeed;

    private bool _charging;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => _charging ? YetiConfig.RunSpeed / YetiConfig.WalkSpeed : 1f;

    // Committed to a slam, it no longer turns after its target: the fists come down where the wind-up aimed them
    /// <inheritdoc />
    protected override bool FacesTarget => !Animation.IsPlaying(SlamClip);

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => YetiConfig.NoticeRangeBlocks;

    /// <inheritdoc />
    public override string AttackClip => SwipeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 4;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        SlamAction => SlamClip,
        ThrowAction => ThrowClip,
        RoarAction => RoarClip,
        _ => SwipeClip,
    };

    // The slam's wind-up plays slower than authored: the fists hang overhead long enough to read and leave the ring
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) => variant == SlamAction ? YetiConfig.SlamWindupFactor : 1f;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked;

    /// <inheritdoc />
    public override int StrikeDamage => _slamming ? YetiConfig.SlamDamage : YetiConfig.SwipeDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        _slamming ? YetiConfig.SlamKnockbackSpeed : YetiConfig.SwipeKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift =>
        _slamming ? YetiConfig.SlamKnockbackLift : YetiConfig.SwipeKnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => _slamming
        ? InSlamRing(_slamPoint, eye)
        : MobTargets.InMeleeReach(Position, eye, YetiConfig.SwipeReach);

    /// <summary>Whether a slam that struck the ground at <paramref name="point"/> reaches a player whose eye is at
    /// <paramref name="eye"/>: within <see cref="YetiConfig.SlamRadiusBlocks"/> of it, their feet within
    /// <see cref="YetiConfig.SlamHeightBlocks"/> of that ground (so a jump at the impact clears the ring).</summary>
    public static bool InSlamRing(Vector3 point, Vector3 eye) =>
        MobTargets.InShockwave(point, eye, YetiConfig.SlamRadiusBlocks, YetiConfig.SlamHeightBlocks);

    /// <summary>Where a slam started now would strike: <see cref="YetiConfig.SlamForwardBlocks"/> in front of it, at
    /// its feet.</summary>
    public Vector3 SlamPointAhead => Feet + FacingDirection * YetiConfig.SlamForwardBlocks;

    /// <summary>Where a boulder leaves its hands: over its head, a little in front.</summary>
    public Vector3 BoulderOrigin =>
        Feet + FacingDirection * YetiConfig.BoulderReleaseForward + new Vector3(0f, YetiConfig.BoulderReleaseHeight * BodyScale, 0f);

    /// <summary>Whether a roar from a yeti centered at <paramref name="center"/> reaches a player whose eye is at
    /// <paramref name="eye"/>: within <see cref="YetiConfig.RoarRadiusBlocks"/> in 3D.</summary>
    public static bool RoarReaches(Vector3 center, Vector3 eye) =>
        Vector3.DistanceSquared(center, eye) <= YetiConfig.RoarRadiusBlocks * YetiConfig.RoarRadiusBlocks;

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and run clips, swipe
    /// and slam clips carrying the impact event, a throw clip carrying the release event and a roar clip carrying the
    /// roar event.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Yeti";
        EntityContract.RequireHumanoid(type, kind, SwipeClip, ImpactEvent);
        EntityContract.RequireClip(type, kind, SprintClip);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, SlamClip), ImpactEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, ThrowClip), ReleaseEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, RoarClip), RoarEvent);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (IsProvoked) return true;
        var range = YetiConfig.NoticeRangeBlocks;
        return NearestThreatSquared(targets) <= range * range;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _anger = YetiConfig.AngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _swipeCooldown = MathF.Max(0f, _swipeCooldown - scaledDelta);
        _slamCooldown = MathF.Max(0f, _slamCooldown - scaledDelta);
        _throwCooldown = MathF.Max(0f, _throwCooldown - scaledDelta);
        _roarCooldown = MathF.Max(0f, _roarCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
        TickShow(scaledDelta);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        TickShow(deltaTime);
        // A mirror's blows are the server's; its own clip events only raise the shows
        if (Animation.ConsumeEvent(ImpactEvent) && _slamming) LandSlam();
        if (Animation.ConsumeEvent(RoarEvent)) _roarShown = true;
    }

    // The slam's wind-up and its ring run on their own clocks, here and on a mirror alike
    private void TickShow(float deltaTime)
    {
        _slamWindupLeft = IsDying ? 0f : MathF.Max(0f, _slamWindupLeft - deltaTime);
        _ringLeft = MathF.Max(0f, _ringLeft - deltaTime);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        _charging = false;
        // Somebody it cannot hurt (creative, flying) is only watched: no attack, and its anger runs out
        if (target.IsImmune) return Vector3.Zero;
        var sees = SeesTarget(EyePoint, target, chunks);
        if (sees) _anger = YetiConfig.AngerSeconds;

        // The first sight of somebody: the roar, which is also its warning
        if (!_roared)
        {
            _roared = true;
            Roar();
            return Vector3.Zero;
        }

        if (dist <= YetiConfig.SlamTriggerReach && _slamCooldown <= 0f && IsGrounded)
        {
            StartAttack(SlamAction);
            _slamCooldown = YetiConfig.SlamCooldownSeconds;
            // A swipe never follows a slam at once
            _swipeCooldown = MathF.Max(_swipeCooldown, YetiConfig.SwipeCooldownSeconds * 0.5f);
            return Vector3.Zero;
        }

        var inSwipe = MobTargets.InMeleeReach(Position, target.Eye, YetiConfig.SwipeReach);
        if (inSwipe && _swipeCooldown <= 0f)
        {
            StartAttack(SwipeAction);
            _swipeCooldown = YetiConfig.SwipeCooldownSeconds;
            return Vector3.Zero;
        }

        if (sees && IsGrounded && _throwCooldown <= 0f
            && dist >= YetiConfig.ThrowMinBlocks && dist <= YetiConfig.ThrowMaxBlocks)
        {
            _aim = ChestOf(target.Eye);
            StartAttack(ThrowAction);
            _throwCooldown = YetiConfig.ThrowCooldownSeconds;
            return Vector3.Zero;
        }

        if (_roarCooldown <= 0f && RoarReaches(Position, target.Eye) && !inSwipe)
        {
            Roar();
            return Vector3.Zero;
        }

        if (inSwipe) return Vector3.Zero;
        _charging = dist > YetiConfig.RunBeyondBlocks;
        return toward;
    }

    private void Roar()
    {
        StartAttack(RoarAction);
        _roarCooldown = YetiConfig.RoarCooldownSeconds;
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        _slamming = variant == SlamAction;
        if (!_slamming) return;
        _slamPoint = SlamPointAhead;
        var clip = Animation.Find(SlamClip);
        _slamWindupSeconds = clip == null ? 0f : ImpactTime(clip) * YetiConfig.SlamWindupFactor;
        _slamWindupLeft = _slamWindupSeconds;
    }

    private static float ImpactTime(AnimationClip clip)
    {
        foreach (var e in clip.Events)
            if (string.Equals(e.Name, ImpactEvent, StringComparison.OrdinalIgnoreCase)) return e.Time;
        return 0f;
    }

    /// <inheritdoc />
    public override bool TryTakeStrike()
    {
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        if (_slamming) LandSlam();
        return true;
    }

    // The fists are down: the wind-up is over, the ring runs out and the looks take the strike
    private void LandSlam()
    {
        _slamWindupLeft = 0f;
        _ringLeft = YetiConfig.SlamRingSeconds;
        _slamLanded = _slamPoint;
    }

    /// <summary>True once per slam, when its fists struck the ground at <paramref name="at"/>, on the authoritative
    /// world and on a client's mirror alike: the looks heave the ground and shake the view there.</summary>
    public bool TryTakeSlamLanded(out Vector3 at)
    {
        at = _slamLanded ?? default;
        if (_slamLanded == null) return false;
        _slamLanded = null;
        return true;
    }

    /// <summary>True once per roar, at the roar clip's roar event; the manager then chills everybody
    /// <see cref="RoarReaches"/> holds. Authoritative side.</summary>
    public bool TryTakeRoar()
    {
        if (IsDying || IsDead || !Animation.ConsumeEvent(RoarEvent)) return false;
        _roarShown = true;
        return true;
    }

    /// <summary>True once per roar on either side, for its looks (the breath of frost) and its sound.</summary>
    public bool TryTakeRoarShown()
    {
        if (!_roarShown) return false;
        _roarShown = false;
        return true;
    }

    /// <summary>True once per throw, at the throw clip's release, with where the boulder leaves and its velocity on
    /// the high arc toward the chest it was aimed at when the throw began; the manager launches it.</summary>
    public bool TryTakeBoulder(out Vector3 origin, out Vector3 velocity)
    {
        origin = BoulderOrigin;
        velocity = default;
        if (IsDying || IsDead || !Animation.ConsumeEvent(ReleaseEvent)) return false;
        velocity = LobVelocity(origin, _aim);
        return true;
    }

    /// <summary>
    /// The velocity of a boulder lobbed from <paramref name="from"/> onto <paramref name="to"/>: the arc that takes
    /// <see cref="YetiConfig.BoulderFlightSeconds"/> and <see cref="YetiConfig.BoulderFlightSecondsPerBlock"/> more a
    /// block of ground it covers, so it rises well over its mark and comes down on it from above at any distance, with
    /// the time in the air a player needs to step out from under it.
    /// </summary>
    public static Vector3 LobVelocity(Vector3 from, Vector3 to)
    {
        var delta = to - from;
        var ground = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
        var seconds = YetiConfig.BoulderFlightSeconds + YetiConfig.BoulderFlightSecondsPerBlock * ground;
        return new Vector3(delta.X / seconds, delta.Y / seconds + 0.5f * ThrownProjectile.Gravity * seconds,
            delta.Z / seconds);
    }
}
