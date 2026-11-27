using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The crab: the beach's scuttler, neutral until hurt. It wanders the sand and ignores everyone, however close,
/// until a blow lands. Provoked, it raises its claws once (its <c>threaten</c> clip), then scuttles after its attacker
/// and pinches at the <see cref="ImpactEvent"/> of its <c>pinch</c> clip, which the manager bills to whoever is still
/// in reach (<see cref="TryTakeStrike"/>). Its anger outlasts its last sight of the target by
/// <see cref="WildlifeConfig.CrabAngerSeconds"/>. Its eight legs are clip-driven. Main thread only.
/// </summary>
public sealed class Crab(EntityType type, Vector3 position, bool spawnIn = true)
    : Animal(type, position, WildlifeConfig.CrabWalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/crab.json</c>).</summary>
    public const string EntityName = "crab";

    public const string PinchClip = "pinch";
    public const string ThreatenClip = "threaten";

    /// <summary>Timeline event on the pinch clip at which the claw closes.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>The groups the clips key: the body with its claws, and the eight legs of the crawlers' contract.</summary>
    private static readonly string[] Parts =
    [
        "Body", "ArmL", "ArmR", "ClawL", "ClawR", "PincerL", "PincerR",
        "LegR1", "LegR2", "LegR3", "LegR4", "LegL1", "LegL2", "LegL3", "LegL4",
    ];

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int PinchAction = 0;
    private const int ThreatenAction = 1;

    private float _anger;
    private bool _threatened;
    private float _pinchCooldown;

    /// <summary>Whether the crab is angry: it goes after whoever hurt it.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Crab;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WildlifeConfig.CrabHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WildlifeConfig.CrabHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.CrabShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.CrabWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.CrabJumpSpeed;

    // Angry it scuttles along faster on the same walk cycle
    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsProvoked && _threatened ? WildlifeConfig.CrabChaseSpeedFactor : 1f;

    /// <inheritdoc />
    public override string AttackClip => PinchClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == ThreatenAction ? ThreatenClip : PinchClip;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked;

    /// <inheritdoc />
    public override int StrikeDamage => WildlifeConfig.CrabPinchDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WildlifeConfig.CrabKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => WildlifeConfig.CrabKnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, WildlifeConfig.CrabPinchReach);

    /// <summary>Throws, naming the model file, unless the model has the body, claw and leg groups, idle and walk
    /// clips, a threaten clip and a pinch clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "Crab", Parts);
        EntityContract.RequireClip(type, "Crab", EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, "Crab", EntityAnimator.WalkClip);
        EntityContract.RequireClip(type, "Crab", ThreatenClip);
        EntityContract.RequireEvent(type, "Crab", EntityContract.RequireClip(type, "Crab", PinchClip), ImpactEvent);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) => IsProvoked;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0) return;
        // A crab that was calm owes its threat display again
        if (!IsProvoked) _threatened = false;
        _anger = WildlifeConfig.CrabAngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _pinchCooldown = MathF.Max(0f, _pinchCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (!_threatened)
        {
            _threatened = true;
            Animation.CutAction();
            StartAttack(ThreatenAction);
            return Vector3.Zero;
        }

        // Its claws stay up while the display plays out
        if (Animation.IsPlaying(ThreatenClip)) return Vector3.Zero;
        if (SeesTarget(EyePoint, target, chunks)) _anger = WildlifeConfig.CrabAngerSeconds;
        if (!StrikeReaches(target.Eye)) return toward;
        if (_pinchCooldown > 0f) return Vector3.Zero;

        StartAttack(PinchAction);
        _pinchCooldown = WildlifeConfig.CrabPinchCooldownSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);
}
