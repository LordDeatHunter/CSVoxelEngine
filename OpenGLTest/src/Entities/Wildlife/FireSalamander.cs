using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The fire salamander: a low, sprawling lizard of the Charred province, black with molten blotches, neutral until
/// hurt. Calm it strolls and now and then flattens itself on the warm ground (its <c>bask</c> clip), whoever stands
/// beside it. A blow makes it angry for <see cref="WildlifeConfig.SalamanderAngerSeconds"/> past its last sight of
/// its target: it rears and hisses once (<c>threat</c>), then runs its attacker down and bites at the
/// <see cref="ImpactEvent"/> of its <c>bite</c> clip, which the manager bills to whoever is still in reach
/// (<see cref="TryTakeStrike"/>) and which sets them burning (<see cref="StrikeEffect"/>). Fire and lava never hurt
/// it (its entity file). Main thread only.
/// </summary>
public sealed class FireSalamander : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/fire_salamander.json</c>).</summary>
    public const string EntityName = "fire_salamander";

    public const string BiteClip = "bite";
    public const string ThreatClip = "threat";
    public const string BaskClip = "bask";
    public const string ChaseClip = "run";

    /// <summary>Timeline event on the bite clip at which the jaws close.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>The status effect its bite leaves.</summary>
    public const string BurningEffect = "burning";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int BiteAction = 0;
    private const int ThreatAction = 1;
    private const int BaskAction = 2;

    private float _anger;
    private bool _threatened;
    private float _biteCooldown;
    private float _baskIn = Roll(WildlifeConfig.SalamanderBaskMinSeconds, WildlifeConfig.SalamanderBaskMaxSeconds);

    public FireSalamander(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, WildlifeConfig.SalamanderWalkSpeed, spawnIn)
    {
    }

    /// <summary>Whether it is angry: it runs down whoever it reacts to.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.FireSalamander;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WildlifeConfig.SalamanderHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WildlifeConfig.SalamanderHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.SalamanderShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.SalamanderWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.SalamanderJumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsProvoked && _threatened ? RunSpeed / WalkSpeed : 1f;

    /// <inheritdoc />
    protected override string RunClip => ChaseClip;

    /// <inheritdoc />
    protected override float RunSpeed => WildlifeConfig.SalamanderRunSpeed;

    /// <inheritdoc />
    public override string AttackClip => BiteClip;

    /// <inheritdoc />
    protected override int AttackVariants => 3;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        ThreatAction => ThreatClip,
        BaskAction => BaskClip,
        _ => BiteClip,
    };

    // Only its basking is a habit it drops; the hiss and the bite play out
    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(BaskClip);

    /// <inheritdoc />
    protected override bool ActsThroughAction => Animation.IsPlaying(BaskClip);

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked;

    /// <inheritdoc />
    public override int StrikeDamage => WildlifeConfig.SalamanderBiteDamage;

    /// <inheritdoc />
    public override string StrikeEffect => BurningEffect;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WildlifeConfig.SalamanderKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => WildlifeConfig.SalamanderKnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => InBiteReach(Position, eye);

    /// <summary>Whether a salamander centered at <paramref name="center"/> can bite a player whose eye is at
    /// <paramref name="eye"/>.</summary>
    public static bool InBiteReach(Vector3 center, Vector3 eye) =>
        MobTargets.InMeleeReach(center, eye, WildlifeConfig.SalamanderBiteReach);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names
    /// with idle, walk, run, bask and threat clips and a bite clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "FireSalamander", BiteClip, ImpactEvent);
        foreach (var clip in (string[])[ChaseClip, BaskClip, ThreatClip])
            EntityContract.RequireClip(type, "FireSalamander", clip);
    }

    // Calm it minds nobody, however close they stand
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) => IsProvoked;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0) return;
        // A salamander that was calm owes its hiss again
        if (!IsProvoked) _threatened = false;
        _anger = WildlifeConfig.SalamanderAngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _biteCooldown = MathF.Max(0f, _biteCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (!_threatened)
        {
            _threatened = true;
            Animation.CutAction();
            StartAttack(ThreatAction);
            return Vector3.Zero;
        }

        // Its anger holds for as long as it can see whom it is after
        if (SeesTarget(EyePoint, target, chunks)) _anger = WildlifeConfig.SalamanderAngerSeconds;
        if (!InBiteReach(Position, target.Eye)) return toward;
        if (_biteCooldown > 0f) return Vector3.Zero;

        StartAttack(BiteAction);
        _biteCooldown = WildlifeConfig.SalamanderBiteCooldownSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        if (IsProvoked) return;
        _baskIn -= deltaTime;
        if (_baskIn > 0f || !IsGrounded || Animation.IsActionPlaying) return;
        _baskIn = Roll(WildlifeConfig.SalamanderBaskMinSeconds, WildlifeConfig.SalamanderBaskMaxSeconds);
        StartAttack(BaskAction);
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => Animation.ConsumeEvent(ImpactEvent);
}
