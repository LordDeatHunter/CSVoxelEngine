using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The critters that carry a shell and withdraw into it, four species of one habit: the <b>snail</b> of the damp
/// ground, the <b>crystal snail</b> of the crystal caves (its shell a glowing shard), the <b>hermit crab</b> of the
/// beaches and the <b>skull crab</b> of hell's ashlands, which wears a skull. One strolls about until somebody a hit
/// could hurt comes within <see cref="WildlifeConfig.ShellWithdrawRangeBlocks"/>; then it stops and holds its
/// <see cref="HideClip"/> pose, and comes out again <see cref="WildlifeConfig.ShellHideSeconds"/> after the last
/// moment anybody was that near. The snails and the hermit crab are critters of one hit point (<see cref="Critter"/>):
/// the shell saves them from nothing. The skull crab takes a few blows and, hurt, comes out after whoever did it for
/// <see cref="WildlifeConfig.SkullCrabAngerSeconds"/>, pinching at the <see cref="ImpactEvent"/> of its
/// <see cref="PinchClip"/> clip with a short poison. Whether it is withdrawn rides its <see cref="Posture"/>, so a
/// client's mirror hides with it. Main thread only.
/// </summary>
public sealed class ShellCritter(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Critter(type, position, WalkSpeedOf(kind), spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string SnailName = "snail";

    /// <inheritdoc cref="SnailName" />
    public const string CrystalSnailName = "crystal_snail";

    /// <inheritdoc cref="SnailName" />
    public const string HermitCrabName = "hermit_crab";

    /// <inheritdoc cref="SnailName" />
    public const string SkullCrabName = "skull_crab";

    /// <summary>The looping pose it holds withdrawn into its shell.</summary>
    public const string HideClip = "hide";

    /// <summary>The skull crab's attack.</summary>
    public const string PinchClip = "pinch";

    /// <summary>Timeline event on the pinch clip at which the claws close.</summary>
    public const string ImpactEvent = "impact";

    private const string PoisonEffect = "poison";

    private const byte WithdrawnBit = 1;

    private float _hideSeconds;
    private bool _withdrawn;
    private float _anger;
    private float _pinchCooldown;
    private Vector3? _wrongedFrom;
    private IMobTarget? _offender;

    /// <summary>Whether <paramref name="kind"/> is one of the two snails (the slow ones) rather than a crab.</summary>
    public static bool IsSnail(WildlifeKind kind) => kind is WildlifeKind.Snail or WildlifeKind.CrystalSnail;

    /// <summary>The drawn body height of <paramref name="kind"/>.</summary>
    public static float HeightOf(WildlifeKind kind) =>
        IsSnail(kind) ? WildlifeConfig.SnailHeight : WildlifeConfig.ShellCrabHeight;

    /// <summary>Half the drawn body's horizontal edge for <paramref name="kind"/>.</summary>
    public static float HalfExtentOf(WildlifeKind kind) =>
        IsSnail(kind) ? WildlifeConfig.SnailHalfExtent : WildlifeConfig.ShellCrabHalfExtent;

    private static float WalkSpeedOf(WildlifeKind kind) =>
        IsSnail(kind) ? WildlifeConfig.SnailWalkSpeed : WildlifeConfig.ShellCrabWalkSpeed;

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether it is hidden in its shell right now.</summary>
    public bool IsWithdrawn => _withdrawn;

    /// <summary>Whether it was hurt and is still after whoever did it. Only the skull crab ever is.</summary>
    public bool IsProvoked => _anger > 0f;

    private bool Pinches => kind == WildlifeKind.SkullCrab;

    /// <inheritdoc />
    protected override float DrawnHeight => HeightOf(kind);

    /// <inheritdoc />
    protected override float DrawnHalfWidth => HalfExtentOf(kind);

    /// <inheritdoc />
    protected override float WalkSpeed => WalkSpeedOf(kind);

    // Nothing in a shell jumps: it only climbs the single steps the walk takes by itself. An angry one follows up a block
    /// <inheritdoc />
    protected override float JumpSpeed => IsProvoked ? MobConfig.StepJumpSpeed : WildlifeConfig.BeetleJumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsProvoked ? WildlifeConfig.SkullCrabChaseSpeedFactor : 1f;

    /// <inheritdoc />
    protected override bool FacesTarget => IsProvoked;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked;

    /// <inheritdoc />
    public override string AttackClip => Pinches ? PinchClip : base.AttackClip;

    /// <inheritdoc />
    public override int StrikeDamage => Pinches ? WildlifeConfig.SkullCrabPinchDamage : 0;

    /// <inheritdoc />
    public override string? StrikeEffect => Pinches ? PoisonEffect : null;

    /// <inheritdoc />
    public override float StrikeEffectScale => WildlifeConfig.SkullCrabPoisonScale;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) =>
        Pinches && MobTargets.InMeleeReach(Position, eye, WildlifeConfig.SkullCrabPinchReach);

    /// <inheritdoc />
    public override bool TryTakeStrike() => Pinches && Animation.ConsumeEvent(ImpactEvent);

    /// <inheritdoc />
    public override IMobTarget? Quarry => IsProvoked ? _offender : null;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (!IsProvoked)
            return NearestThreatSquared(targets)
                   <= WildlifeConfig.ShellWithdrawRangeBlocks * WildlifeConfig.ShellWithdrawRangeBlocks;
        // Whoever stands nearest to where the wrong came from did it
        if (_wrongedFrom is { } from)
        {
            _wrongedFrom = null;
            _offender = NearestTo(targets, from);
        }
        return true;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0 || !Pinches) return;
        _anger = WildlifeConfig.SkullCrabAngerSeconds;
        _hideSeconds = 0f;
        SetWithdrawn(false);
    }

    /// <inheritdoc />
    protected override void OnWronged(Vector3 from)
    {
        if (Pinches) _wrongedFrom = from;
    }

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune;

    /// <inheritdoc />
    public override byte Posture => _withdrawn ? WithdrawnBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => SetWithdrawn((posture & WithdrawnBit) != 0);

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and its idle, walk and
    /// hide clips, and the skull crab's a pinch clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type)
    {
        ValidateWalker(type, "ShellCritter");
        EntityContract.RequireClip(type, "ShellCritter", HideClip);
        if (string.Equals(type.Name, SkullCrabName, StringComparison.OrdinalIgnoreCase))
            EntityContract.RequireEvent(type, "ShellCritter", EntityContract.RequireClip(type, "ShellCritter", PinchClip),
                ImpactEvent);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _anger = MathF.Max(0f, _anger - scaledDelta);
        _pinchCooldown = MathF.Max(0f, _pinchCooldown - scaledDelta);
        if (_hideSeconds <= 0f) return;
        _hideSeconds -= scaledDelta;
        if (_hideSeconds <= 0f) SetWithdrawn(false);
    }

    // Somebody is near: into the shell, and the wait to come out starts over. An angry one goes for them instead
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (IsProvoked)
        {
            if (!StrikeReaches(target.Eye)) return toward;
            if (_pinchCooldown > 0f) return Vector3.Zero;
            StartAttack();
            _pinchCooldown = WildlifeConfig.SkullCrabPinchCooldownSeconds;
            return Vector3.Zero;
        }
        _hideSeconds = WildlifeConfig.ShellHideSeconds;
        SetWithdrawn(true);
        return Vector3.Zero;
    }

    // Withdrawn it stays where it is, whatever it would have strolled to
    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks) =>
        base.Locomote(_withdrawn ? Vector3.Zero : move, target, _withdrawn ? null : wander, deltaTime, chunks);

    private void SetWithdrawn(bool withdrawn)
    {
        if (withdrawn == _withdrawn) return;
        _withdrawn = withdrawn;
        Animation.SetGait(withdrawn ? HideClip : EntityAnimator.IdleClip,
            withdrawn ? HideClip : EntityAnimator.WalkClip, WalkSpeed);
    }
}
