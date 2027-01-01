using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Guarding;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The King Crab: the crab's oversized kin and a sandy beach's miniboss (<c>king_crab.json</c>, <c>"miniboss": true</c>),
/// on the crab's rig with two more clips. Unlike a crab it minds a player who comes within
/// <see cref="KingCrabConfig.NoticeRangeBlocks"/>: it raises its claws once (<c>threaten</c>), then goes after them.
/// Up close it pinches (<c>pinch</c>'s <see cref="ImpactEvent"/>); within <see cref="KingCrabConfig.SlamTriggerReach"/>
/// it brings both claws down on the sand in front of it (<c>slam</c>, its wind-up stretched as the telegraph), which at
/// its impact hurts and throws back every player near that spot on the ground, so a dodge or a jump back escapes it.
/// Between attacks it holds its claws up before its face (<c>guard</c>, a loop) for a while: a blow from its front then
/// deals only <see cref="KingCrabConfig.GuardFrontShare"/> of its damage (<see cref="ScaleDamage"/>), so flanking pays.
/// The guard rides the wire posture (<see cref="GuardBit"/>) and the attacks the attack count, so a client's mirror
/// shows both. Main thread only.
/// </summary>
public sealed class KingCrab(EntityType type, Vector3 position, bool spawnIn = true)
    : Animal(type, position, KingCrabConfig.WalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/king_crab.json</c>).</summary>
    public const string EntityName = "king_crab";

    public const string SlamClip = "slam";

    /// <summary>Timeline event on the pinch and slam clips at which the claws close or strike the sand.</summary>
    public const string ImpactEvent = Crab.ImpactEvent;

    /// <summary>The bit of its <see cref="Posture"/> that says its claws are up.</summary>
    public const byte GuardBit = 0x01;

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int PinchAction = 0;
    private const int ThreatenAction = 1;
    private const int SlamAction = 2;

    private float _anger;
    private bool _threatened;
    private float _pinchCooldown;
    private float _slamCooldown;
    private float _guardSeconds;
    private float _guardCooldown;
    private bool _guarding;
    private Vector3 _slamPoint;
    private bool _striking;

    /// <summary>Whether it is after somebody: a player it noticed or one that hurt it.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <summary>Whether its claws are up before its face: a frontal blow lands only in part.</summary>
    public bool IsGuarding => _guarding;

    /// <summary>Where the slam that landed last struck the sand (its feet level).</summary>
    public Vector3 SlamPoint => _slamPoint;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.KingCrab;

    /// <inheritdoc />
    protected override float BaseBodyHeight => KingCrabConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => KingCrabConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => KingCrabConfig.ShoveSpeed;

    /// <inheritdoc />
    public override float DeathSeconds => KingCrabConfig.DeathSeconds;

    /// <inheritdoc />
    protected override float WalkSpeed => KingCrabConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => KingCrabConfig.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsProvoked && _threatened ? KingCrabConfig.ChaseSpeedFactor : 1f;

    // Committed to a slam, it no longer turns after its target: the claws come down where the wind-up aimed them
    /// <inheritdoc />
    protected override bool FacesTarget => !Animation.IsPlaying(SlamClip);

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => KingCrabConfig.NoticeRangeBlocks;

    /// <inheritdoc />
    public override string AttackClip => Crab.PinchClip;

    /// <inheritdoc />
    protected override int AttackVariants => 3;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        ThreatenAction => Crab.ThreatenClip,
        SlamAction => SlamClip,
        _ => Crab.PinchClip,
    };

    // The slam's wind-up plays slower than authored: the claws hang up there long enough to read and dodge
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) => variant == SlamAction ? 1.4f : 1f;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked;

    /// <inheritdoc />
    public override int StrikeDamage => _striking ? KingCrabConfig.SlamDamage : KingCrabConfig.PinchDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        _striking ? KingCrabConfig.SlamKnockbackSpeed : KingCrabConfig.PinchKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift =>
        _striking ? KingCrabConfig.SlamKnockbackLift : KingCrabConfig.PinchKnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => _striking
        ? MobTargets.InShockwave(_slamPoint, eye, KingCrabConfig.SlamRadiusBlocks, KingCrabConfig.SlamHeightBlocks)
        : MobTargets.InMeleeReach(Position, eye, KingCrabConfig.PinchReach);

    /// <summary>Where a slam started now would strike: <see cref="KingCrabConfig.SlamForwardBlocks"/> in front of it, at
    /// its feet.</summary>
    public Vector3 SlamPointAhead =>
        Feet + FacingDirection * KingCrabConfig.SlamForwardBlocks;

    /// <summary>Throws, naming the model file, unless the model has the crab's groups and clips plus a slam clip
    /// carrying the impact event and a guard clip.</summary>
    public static void ValidateContent(EntityType type)
    {
        Crab.ValidateContent(type);
        EntityContract.RequireEvent(type, "KingCrab", EntityContract.RequireClip(type, "KingCrab", SlamClip), ImpactEvent);
        EntityContract.RequireClip(type, "KingCrab", GuardClip);
    }

    /// <summary>Whether a blow from <paramref name="from"/> meets its raised claws: they are up and it comes from
    /// within <see cref="KingCrabConfig.GuardHalfAngleDegrees"/> of its front.</summary>
    public bool GuardCovers(Vector3 from) =>
        _guarding && MobGuard.FromFront(Position, FacingDirection, from, KingCrabConfig.GuardHalfAngleDegrees);

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        var scaled = base.ScaleDamage(amount, from);
        return GuardCovers(from)
            ? Math.Max(1, (int)MathF.Round(scaled * KingCrabConfig.GuardFrontShare))
            : scaled;
    }

    /// <inheritdoc />
    public override byte Posture => _guarding ? GuardBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => ShowGuard((posture & GuardBit) != 0);

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (IsProvoked) return true;
        var range = KingCrabConfig.NoticeRangeBlocks;
        return NearestThreatSquared(targets) <= range * range;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0) return;
        if (!IsProvoked) _threatened = false;
        _anger = KingCrabConfig.AngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _pinchCooldown = MathF.Max(0f, _pinchCooldown - scaledDelta);
        _slamCooldown = MathF.Max(0f, _slamCooldown - scaledDelta);
        _guardCooldown = MathF.Max(0f, _guardCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
        if (!_guarding) return;
        _guardSeconds -= scaledDelta;
        if (_guardSeconds <= 0f || IsDying) LowerGuard();
        else HoldGuardClip();
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        if (_guarding) HoldGuardClip();
    }

    // An action clip plays once: the claws stay up by playing the guard clip again as soon as it ran out (after the
    // frame's advance, so no frame shows the claws down)
    private void HoldGuardClip()
    {
        if (!Animation.IsActionPlaying) Animation.Play(GuardClip);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (!_threatened)
        {
            _threatened = true;
            LowerGuard();
            Animation.CutAction();
            StartAttack(ThreatenAction);
            return Vector3.Zero;
        }

        // The claws stay up while the display plays out, and a blow plays out before the next begins
        if (Animation.IsPlaying(Crab.ThreatenClip) || Animation.IsPlaying(SlamClip) || Animation.IsPlaying(Crab.PinchClip))
            return Vector3.Zero;
        if (SeesTarget(EyePoint, target, chunks)) _anger = KingCrabConfig.AngerSeconds;

        if (dist <= KingCrabConfig.SlamTriggerReach && _slamCooldown <= 0f)
        {
            Attack(SlamAction);
            _slamPoint = SlamPointAhead;
            _slamCooldown = KingCrabConfig.SlamCooldownSeconds;
            return Vector3.Zero;
        }
        if (StrikeReachesPinch(target.Eye) && _pinchCooldown <= 0f)
        {
            Attack(PinchAction);
            _pinchCooldown = KingCrabConfig.PinchCooldownSeconds;
            return Vector3.Zero;
        }

        // Between its attacks it shields its face from whoever stands close, for a while (the guard clip holds it
        // still), then must lower the claws
        if (!_guarding && _guardCooldown <= 0f && dist <= KingCrabConfig.GuardReach)
        {
            RaiseGuard();
            return Vector3.Zero;
        }
        return StrikeReachesPinch(target.Eye) ? Vector3.Zero : toward;
    }

    private bool StrikeReachesPinch(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, KingCrabConfig.PinchReach);

    // An attack drops the guard first: the claws cannot shield and strike at once
    private void Attack(int action)
    {
        LowerGuard();
        StartAttack(action);
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant) => _striking = variant == SlamAction;

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent) && CurrentVariant != ThreatenAction;

    private void RaiseGuard()
    {
        _guardSeconds = KingCrabConfig.GuardHoldSeconds;
        ShowGuard(true);
    }

    private void LowerGuard()
    {
        if (!_guarding) return;
        _guardCooldown = KingCrabConfig.GuardCooldownSeconds;
        ShowGuard(false);
    }

    // The guard clip loops while the claws are up and is cut when they come down; a server and a client's mirror run
    // the same
    private void ShowGuard(bool up)
    {
        if (up == _guarding) return;
        _guarding = up;
        if (up) Animation.Play(GuardClip);
        else if (Animation.IsPlaying(GuardClip)) Animation.CutAction();
    }
}
