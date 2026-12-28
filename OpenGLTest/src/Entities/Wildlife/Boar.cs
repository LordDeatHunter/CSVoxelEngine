using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Taming;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The boar and its kin, each with its own <see cref="ChargerTuning"/>: the oversized dire boar, the tundra's buffalo and
/// the taiga's moose.
/// Neutral until provoked: one roots about and
/// ignores everyone, however close, until it is wronged (hurt, or milked while wild, <see cref="Animal.Resent"/>).
/// Provoked, it paws the ground once (its <c>threat</c> clip), then charges whoever did it (the nearest player it
/// notices when it cannot tell) in its run and gores at the <see cref="ImpactEvent"/> of its <c>gore</c> clip, which the
/// manager bills to whoever is still in reach (<see cref="TryTakeStrike"/>, <see cref="InGoreReach"/>). Its anger
/// outlasts its last sight of the target by <see cref="ChargerTuning.AngerSeconds"/>, or just lasts that long for one
/// that holds no grudge (the buffalo, the moose). The dire boar is provoked by anyone it notices within
/// <see cref="ChargerTuning.NoticeRangeBlocks"/>; so is the moose, but its threat is a warning, and whoever has backed out
/// of that range when it ends is let be (<see cref="ChargerTuning.WarnsFirst"/>). A tamed one is never provoked. One whose kind can be tamed (the buffalo)
/// minds its food (<see cref="Animal.FoodMood"/>), and runs from whoever rushes it then. Main thread only.
/// </summary>
public sealed class Boar : Animal
{
    /// <summary>The entity file names (<c>assets/data/entities/boar.json</c>, <c>dire_boar.json</c>,
    /// <c>buffalo.json</c>, <c>moose.json</c>).</summary>
    public const string EntityName = "boar";
    public const string DireEntityName = "dire_boar";
    public const string BuffaloName = "buffalo";
    public const string MooseName = "moose";

    public const string GoreClip = "gore";
    public const string ThreatClip = "threat";
    public const string RootClip = "root";
    public const string ChargeClip = "run";

    /// <summary>Timeline event on the gore clip at which the tusks strike.</summary>
    public const string ImpactEvent = "impact";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int GoreAction = 0;
    private const int ThreatAction = 1;
    private const int RootAction = 2;

    private readonly WildlifeKind _kind;
    private readonly ChargerTuning _tuning;
    private float _anger;
    private bool _threatened;
    private bool _warning;
    private Vector3? _wrongedFrom;
    private IMobTarget? _offender;
    private float _goreCooldown;
    private float _rootIn = Roll(WildlifeConfig.BoarRootMinSeconds, WildlifeConfig.BoarRootMaxSeconds);

    /// <summary>One of the boar's kin (<paramref name="kind"/>: the boar, the dire boar, the buffalo, the moose) with its body
    /// center at <paramref name="position"/>.</summary>
    public Boar(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
        : base(type, position, TuningOf(kind).WalkSpeed, spawnIn)
    {
        _kind = kind;
        _tuning = TuningOf(kind);
    }

    /// <summary>The numbers of <paramref name="kind"/> (<see cref="WildlifeConfig"/>).</summary>
    public static ChargerTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Boar => WildlifeConfig.BoarTuning,
        WildlifeKind.DireBoar => WildlifeConfig.DireBoarTuning,
        WildlifeKind.Buffalo => WildlifeConfig.BuffaloTuning,
        WildlifeKind.Moose => WildlifeConfig.MooseTuning,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not one of the boar's kin"),
    };

    /// <summary>Whether this is the dire boar.</summary>
    public bool IsDire => _kind == WildlifeKind.DireBoar;

    /// <summary>Whether the boar is angry: it charges whoever it reacts to.</summary>
    public bool IsProvoked => _anger > 0f;

    // The dire boar is a fight worth reading: its bar always shows, an ordinary boar's once it is hurt or angry
    /// <inheritdoc />
    public override bool ShowsHealthbar => IsDire || IsProvoked || base.ShowsHealthbar;

    /// <inheritdoc />
    public override WildlifeKind Kind => _kind;

    /// <inheritdoc />
    protected override float BaseBodyHeight => _tuning.Height / Type.Scale;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => _tuning.HalfExtent / Type.Scale;

    /// <inheritdoc />
    public override float ShoveSpeed => _tuning.ShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => _tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.BoarJumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor =>
        IsProvoked && _threatened || IsBolting || IsHurryingHome ? RunSpeed / WalkSpeed : 1f;

    /// <inheritdoc />
    protected override string RunClip => ChargeClip;

    /// <inheritdoc />
    protected override float RunSpeed => _tuning.ChargeSpeed;

    /// <inheritdoc />
    public override string AttackClip => GoreClip;

    /// <inheritdoc />
    protected override int AttackVariants => 3;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        ThreatAction => ThreatClip,
        RootAction => RootClip,
        _ => GoreClip,
    };

    // Only its rooting is a habit it drops; the threat and the gore play out
    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(RootClip);

    /// <inheritdoc />
    protected override bool ActsThroughAction => Animation.IsPlaying(RootClip);

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked;

    /// <summary>How far the tusks reach from the body center.</summary>
    public float GoreReach => _tuning.GoreReach;

    /// <inheritdoc />
    public override int StrikeDamage => _tuning.GoreDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => _tuning.KnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => _tuning.KnockbackLift;

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) => InGoreReach(Position, eye, GoreReach);

    /// <summary>Whether a boar centered at <paramref name="center"/> with the given <paramref name="reach"/>
    /// can gore a player whose eye is at <paramref name="eye"/>.</summary>
    public static bool InGoreReach(Vector3 center, Vector3 eye, float reach) =>
        MobTargets.InMeleeReach(center, eye, reach);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group
    /// names with idle, walk, run, root and threat clips and a gore clip carrying the impact event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "Boar", GoreClip, ImpactEvent);
        foreach (var clip in (string[])[ChargeClip, RootClip, ThreatClip])
            EntityContract.RequireClip(type, "Boar", clip);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (IsProvoked)
        {
            FindOffender(targets);
            return true;
        }
        if (IsCalledByFood(targets)) return true;
        var range = _tuning.NoticeRangeBlocks;
        return range > 0f && NearestThreatSquared(targets) <= range * range;
    }

    /// <inheritdoc />
    public override IMobTarget? Quarry => IsProvoked ? _offender : null;

    // Whoever stands nearest to where the wrong came from did it
    private void FindOffender(IReadOnlyList<IMobTarget> targets)
    {
        if (_wrongedFrom is not { } from) return;
        _wrongedFrom = null;
        _offender = NearestTo(targets, from);
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        // A tamed one never turns on its people
        if (amount > 0 && !IsTamed) Provoke();
    }

    /// <inheritdoc />
    protected override void OnWronged(Vector3 from)
    {
        _wrongedFrom = from;
        Provoke();
    }

    /// <inheritdoc />
    protected override void OnTamed()
    {
        _anger = 0f;
        _offender = null;
        Animation.CutAction();
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _goreCooldown = MathF.Max(0f, _goreCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (!IsProvoked)
        {
            if (IsLuredBy(target)) return HeedFood(dist, toward);
            if (IsBolting) return AwayFrom(toward);
            if (_tuning.NoticeRangeBlocks <= 0f) return Vector3.Zero;
            // Noticing them is what angers a dire boar and a crowded moose, whoever wronged it before
            _offender = null;
            Provoke();
            _warning = _tuning.WarnsFirst;
        }

        if (!_threatened)
        {
            _threatened = true;
            Animation.CutAction();
            StartAttack(ThreatAction);
            return Vector3.Zero;
        }

        if (_warning)
        {
            _warning = false;
            if (dist > _tuning.NoticeRangeBlocks)
            {
                _anger = 0f;
                return Vector3.Zero;
            }
        }

        // A grudge holds for as long as it can see whom it is after
        if (_tuning.HoldsGrudge && SeesTarget(EyePoint, target, chunks)) _anger = _tuning.AngerSeconds;
        if (!InGoreReach(Position, target.Eye, GoreReach)) return toward;
        if (_goreCooldown > 0f) return Vector3.Zero;

        StartAttack(GoreAction);
        _goreCooldown = WildlifeConfig.BoarGoreCooldownSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        if (IsProvoked || Bond is { Following: true }) return;
        _rootIn -= deltaTime;
        if (_rootIn > 0f || !IsGrounded || Animation.IsActionPlaying) return;
        _rootIn = Roll(WildlifeConfig.BoarRootMinSeconds, WildlifeConfig.BoarRootMaxSeconds);
        StartAttack(RootAction);
    }

    /// <inheritdoc />
    protected override void OnFoodMood(FoodMood mood)
    {
        if (mood == FoodMood.Wary && IdleActionPlaying) Animation.CutAction();
    }

    // It noses about at their feet
    /// <inheritdoc />
    protected override void Plead()
    {
        if (!Animation.IsActionPlaying) StartAttack(RootAction);
    }

    /// <inheritdoc />
    public override bool TryTakeStrike() => !IsTamed && Animation.ConsumeEvent(ImpactEvent);

    // Makes it angry; a boar that was calm owes its threat display again, and one that was only warning now means it
    private void Provoke()
    {
        if (!IsProvoked) _threatened = false;
        _warning = false;
        _anger = _tuning.AngerSeconds;
    }
}
