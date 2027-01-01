using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The stalking cats: the jungle stalker (PR-11) and the frost lands' frost stalker, one class on a
/// <see cref="StalkerTuning"/> each. A stalker creeps up on whoever comes within
/// <see cref="StalkerTuning.NoticeRangeBlocks"/> (the jungle's with no health bar showing until it is hurt or has
/// pounced once; the frost stalker hunts in the open, in a pack, and its bite leaves frostburn); within pounce range with a clear line it crouches (its <c>crouch</c> clip, the tell), then leaps
/// at the target and strikes as it lands (the <c>pounce</c> clip's impact, billed by the manager to whoever is still
/// in reach), then backs off for a while before it stalks again. Main thread only.
/// </summary>
public sealed class JungleStalker : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/jungle_stalker.json</c>).</summary>
    public const string EntityName = "jungle_stalker";

    /// <summary>The frost stalker's entity file name (<c>assets/data/entities/frost_stalker.json</c>).</summary>
    public const string FrostEntityName = "frost_stalker";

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
    private readonly StalkerTuning _tuning;

    /// <summary>A stalker of <paramref name="kind"/> (<see cref="WildlifeKind.JungleStalker"/> or
    /// <see cref="WildlifeKind.FrostStalker"/>) on that kind's tuning.</summary>
    public JungleStalker(EntityType type, Vector3 position, bool spawnIn = true,
        WildlifeKind kind = WildlifeKind.JungleStalker)
        : base(type, position, TuningOf(kind).WalkSpeed, spawnIn)
    {
        Kind = kind;
        _tuning = TuningOf(kind);
    }

    /// <summary>The numbers of the stalker of <paramref name="kind"/>.</summary>
    public static StalkerTuning TuningOf(WildlifeKind kind) =>
        kind == WildlifeKind.FrostStalker ? StalkerTuning.Frost : StalkerTuning.Jungle;

    /// <summary>Whether it has given itself away (hurt, or after a pounce): only then does its health bar show.</summary>
    public bool IsRevealed => _revealed || !_tuning.Hidden;

    /// <summary>Whether it is crouched for a pounce (the tell).</summary>
    public bool IsCrouching => _crouching > 0f;

    /// <inheritdoc />
    public override WildlifeKind Kind { get; }

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsRevealed && base.ShowsHealthbar;

    /// <inheritdoc />
    protected override float BaseBodyHeight => _tuning.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => _tuning.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => _tuning.ShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => _tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => _tuning.JumpSpeed;

    /// <inheritdoc />
    protected override string RunClip => SprintClip;

    /// <inheritdoc />
    protected override float RunSpeed => _tuning.RunSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => _retreating > 0f ? RunSpeed / WalkSpeed : 1f;

    /// <inheritdoc />
    public override string AttackClip => PounceClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == CrouchAction ? CrouchClip : PounceClip;

    /// <inheritdoc />
    public override int StrikeDamage => _tuning.PounceDamage;

    /// <inheritdoc />
    public override string? StrikeEffect => _tuning.BiteEffect;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => _tuning.KnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => _tuning.KnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, _tuning.StrikeReach);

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
        _revealed || NearestThreatSquared(targets) <= _tuning.NoticeRangeBlocks * _tuning.NoticeRangeBlocks;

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
            && dist >= _tuning.PounceMinBlocks && dist <= _tuning.PounceRangeBlocks)
        {
            _crouching = _tuning.CrouchSeconds;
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
        SetVelocity(flat * _tuning.PounceSpeed + new Vector3(0f, _tuning.PounceLift, 0f));
        StartAttack(PounceAction);
        _pounceCooldown = _tuning.PounceCooldownSeconds;
        _retreating = _tuning.RetreatSeconds;
        _revealed = true;
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);
}
