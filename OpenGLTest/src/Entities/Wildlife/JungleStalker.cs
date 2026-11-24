using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The jungle stalker (plans/PROGRESSION.md PR-11): a big cat that hunts. It creeps up on whoever comes within
/// <see cref="WildlifeConfig.StalkerNoticeRangeBlocks"/> with no health bar showing (hidden) until it is hurt or has
/// pounced once; within pounce range with a clear line it crouches (its <c>crouch</c> clip, the tell), then leaps
/// at the target and strikes as it lands (the <c>pounce</c> clip's impact, billed by the manager to whoever is still
/// in reach), then backs off for a while before it stalks again. Main thread only.
/// </summary>
public sealed class JungleStalker : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/jungle_stalker.json</c>).</summary>
    public const string EntityName = "jungle_stalker";

    public const string CrouchClip = "crouch";
    public const string PounceClip = "pounce";
    public const string SprintClip = "run";

    /// <summary>Timeline event on the pounce clip at which the paws land on the prey.</summary>
    public const string ImpactEvent = "impact";

    private const int PounceAction = 0;
    private const int CrouchAction = 1;

    private float _crouching;
    private bool _pounceDue;
    private float _retreating;
    private float _pounceCooldown;
    private bool _revealed;

    public JungleStalker(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, WildlifeConfig.StalkerWalkSpeed, spawnIn)
    {
    }

    /// <summary>Whether it has given itself away (hurt, or after a pounce): only then does its health bar show.</summary>
    public bool IsRevealed => _revealed;

    /// <summary>Whether it is crouched for a pounce (the tell).</summary>
    public bool IsCrouching => _crouching > 0f;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.JungleStalker;

    /// <inheritdoc />
    public override bool ShowsHealthbar => _revealed && base.ShowsHealthbar;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WildlifeConfig.StalkerHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WildlifeConfig.StalkerHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.StalkerShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.StalkerWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.StalkerJumpSpeed;

    /// <inheritdoc />
    protected override string RunClip => SprintClip;

    /// <inheritdoc />
    protected override float RunSpeed => WildlifeConfig.StalkerRunSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => _retreating > 0f ? RunSpeed / WalkSpeed : 1f;

    /// <inheritdoc />
    public override string AttackClip => PounceClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == CrouchAction ? CrouchClip : PounceClip;

    /// <inheritdoc />
    public override int StrikeDamage => WildlifeConfig.StalkerPounceDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WildlifeConfig.StalkerKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => WildlifeConfig.StalkerKnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, WildlifeConfig.StalkerStrikeReach);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names with
    /// idle, walk, run and crouch clips and a pounce clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "JungleStalker", PounceClip, ImpactEvent);
        foreach (var clip in (string[])[SprintClip, CrouchClip])
            EntityContract.RequireClip(type, "JungleStalker", clip);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        _revealed || NearestThreatSquared(targets) <= WildlifeConfig.StalkerNoticeRangeBlocks * WildlifeConfig.StalkerNoticeRangeBlocks;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _revealed = true;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _pounceCooldown = MathF.Max(0f, _pounceCooldown - scaledDelta);
        _retreating = MathF.Max(0f, _retreating - scaledDelta);
        if (_crouching <= 0f) return;
        _crouching -= scaledDelta;
        if (_crouching <= 0f) _pounceDue = true;
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        // Backing off after a pounce, at a run
        if (_retreating > 0f) return -toward;

        if (_pounceDue)
        {
            _pounceDue = false;
            Pounce(target);
            return Vector3.Zero;
        }
        if (_crouching > 0f) return Vector3.Zero;

        var sees = SeesTarget(EyePoint, target, chunks);
        if (_pounceCooldown <= 0f && sees && IsGrounded
            && dist >= WildlifeConfig.StalkerPounceMinBlocks && dist <= WildlifeConfig.StalkerPounceRangeBlocks)
        {
            _crouching = WildlifeConfig.StalkerCrouchSeconds;
            StartAttack(CrouchAction);
            return Vector3.Zero;
        }
        return toward;
    }

    // The spring: a leap at the target, the strike billed at the pounce clip's impact
    private void Pounce(IMobTarget target)
    {
        var to = new Vector3(target.Eye.X - Position.X, 0f, target.Eye.Z - Position.Z);
        var flat = to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : new Vector3(-MathF.Sin(Facing), 0f, -MathF.Cos(Facing));
        SetVelocity(flat * WildlifeConfig.StalkerPounceSpeed + new Vector3(0f, WildlifeConfig.StalkerPounceLift, 0f));
        StartAttack(PounceAction);
        _pounceCooldown = WildlifeConfig.StalkerPounceCooldownSeconds;
        _retreating = WildlifeConfig.StalkerRetreatSeconds;
        _revealed = true;
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);
}
