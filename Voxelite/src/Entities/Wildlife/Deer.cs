using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Taming;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The deer: a shy grazer that never attacks. It watches a player inside
/// <see cref="WildlifeConfig.DeerAlertRangeBlocks"/> (raising its head once, its <c>alert</c> clip), bolts
/// when one comes within <see cref="WildlifeConfig.DeerFleeRangeBlocks"/> or hurts it, and runs for
/// <see cref="WildlifeConfig.DeerFleeSeconds"/> at <see cref="WildlifeConfig.DeerRunSpeed"/>, veering off
/// the straight line away so a herd scatters. Left alone it wanders and grazes, and a kin whose tuning has a
/// <see cref="GrazerTuning.RestShare"/> (the camel, the cow, the panda) sometimes lies down to rest instead. One whose kind can be
/// tamed minds its food instead (<see cref="Animal.FoodMood"/>): it lifts its head at it, comes for it and looks up at
/// whoever holds it. Main thread only.
/// </summary>
public sealed class Deer : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/deer.json</c>).</summary>
    public const string EntityName = "deer";

    public const string GrazeClip = "graze";
    public const string AlertClip = "alert";
    public const string GallopClip = "run";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int GrazeAction = 0;
    private const int AlertAction = 1;

    private float _fleeSeconds;
    private float _veer;
    private bool _alerted;
    private float _grazeIn = Roll(WildlifeConfig.DeerGrazeMinSeconds, WildlifeConfig.DeerGrazeMaxSeconds);

    /// <inheritdoc cref="EntityName" />
    public const string GoatName = "mountain_goat";

    /// <inheritdoc cref="EntityName" />
    public const string HareName = "snow_hare";

    /// <inheritdoc cref="EntityName" />
    public const string PenguinName = "penguin";

    /// <inheritdoc cref="EntityName" />
    public const string CamelName = "camel";

    /// <inheritdoc cref="EntityName" />
    public const string CowName = "cow";

    /// <inheritdoc cref="EntityName" />
    public const string PandaName = "panda";

    /// <inheritdoc cref="EntityName" />
    public const string OstrichName = "ostrich";

    private readonly WildlifeKind _kind;
    private readonly GrazerTuning _tuning;

    /// <summary>A deer with its body center at <paramref name="position"/>.</summary>
    public Deer(EntityType type, Vector3 position, bool spawnIn = true)
        : this(type, position, WildlifeKind.Deer, spawnIn)
    {
    }

    /// <summary>One of the deer's kin (<paramref name="kind"/>: the deer, the mountain goat, the snow hare, the
    /// penguin, the camel, the cow, the panda, the ostrich) with its body center at <paramref name="position"/>.</summary>
    public Deer(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
        : base(type, position, TuningOf(kind).WalkSpeed, spawnIn)
    {
        _kind = kind;
        _tuning = TuningOf(kind);
    }

    /// <summary>The numbers of <paramref name="kind"/> (<see cref="WildlifeConfig"/>).</summary>
    public static GrazerTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Deer => WildlifeConfig.DeerTuning,
        WildlifeKind.MountainGoat => WildlifeConfig.GoatTuning,
        WildlifeKind.SnowHare => WildlifeConfig.HareTuning,
        WildlifeKind.Penguin => WildlifeConfig.PenguinTuning,
        WildlifeKind.Camel => WildlifeConfig.CamelTuning,
        WildlifeKind.Cow => WildlifeConfig.CowTuning,
        WildlifeKind.Panda => PandaConfig.Tuning,
        WildlifeKind.Ostrich => WildlifeConfig.OstrichTuning,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not one of the deer's kin"),
    };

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
    protected override float JumpSpeed => _tuning.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor =>
        IsFleeing || IsHurryingHome ? _tuning.RunSpeed / _tuning.WalkSpeed : 1f;

    /// <inheritdoc />
    protected override string RunClip => GallopClip;

    /// <inheritdoc />
    protected override float RunSpeed => _tuning.RunSpeed;

    /// <inheritdoc />
    public override string AttackClip => GrazeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == AlertAction ? AlertClip : GrazeClip;

    // Both of its clips are habits it drops the moment it has to run
    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsActionPlaying;

    /// <inheritdoc />
    protected override bool ActsThroughAction => true;

    /// <summary>Whether the deer is running away.</summary>
    public bool IsFleeing => _fleeSeconds > 0f || IsBolting;

    /// <inheritdoc />
    protected override bool FacesTarget => !IsFleeing;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsFleeing;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        !IsTamed && (IsFleeing || NearestThreatSquared(targets)
            <= _tuning.AlertRangeBlocks * _tuning.AlertRangeBlocks || IsCalledByFood(targets));

    /// <summary>Throws, naming the model file, unless the model is a rig on the humanoid group names
    /// (a bird's wings are its arms) with idle, walk, run, graze and alert clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "Deer", EntityContract.HumanoidParts);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, EntityAnimator.WalkClip, GallopClip, GrazeClip, AlertClip])
            EntityContract.RequireClip(type, "Deer", clip);
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        // A tamed one never runs from its people
        if (amount > 0 && !IsTamed) Bolt();
    }

    /// <inheritdoc />
    protected override void OnWronged(Vector3 from) => Bolt();

    /// <inheritdoc />
    protected override void OnTamed()
    {
        _fleeSeconds = 0f;
        Animation.CutAction();
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _fleeSeconds = MathF.Max(0f, _fleeSeconds - scaledDelta);

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        // Its food held out calls the flight off
        if (IsLuredBy(target))
        {
            _fleeSeconds = 0f;
            return HeedFood(dist, toward);
        }
        if (dist <= _tuning.FleeRangeBlocks) Bolt();
        if (IsFleeing) return AwayFrom(toward, _veer);

        // Inside the alert range: it stands and watches, lifting its head the first time
        if (!_alerted)
        {
            _alerted = true;
            StartAttack(AlertAction);
        }
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        _alerted = false;
        _grazeIn -= deltaTime;
        // A pet on its way to its owner stops for no grass
        if (_grazeIn > 0f || !IsGrounded || Animation.IsActionPlaying || Bond is { Following: true }) return;
        _grazeIn = Roll(WildlifeConfig.DeerGrazeMinSeconds, WildlifeConfig.DeerGrazeMaxSeconds);
        // A species that rests by day (the camel) lies down for a while instead of grazing now and then
        if (Random.Shared.NextSingle() < _tuning.RestShare)
            Nap(Roll(WildlifeConfig.GrazerRestMinSeconds, WildlifeConfig.GrazerRestMaxSeconds));
        else
            StartAttack(GrazeAction);
    }

    /// <inheritdoc />
    protected override void OnFoodMood(FoodMood mood)
    {
        if (mood == FoodMood.Spooked) TurnTail();
        if (mood != FoodMood.Wary) return;
        _alerted = true;
        StartAttack(AlertAction);
    }

    // It looks up at them
    /// <inheritdoc />
    protected override void Plead()
    {
        if (!Animation.IsActionPlaying) StartAttack(AlertAction);
    }

    // Starts (or keeps up) a flight
    private void Bolt()
    {
        if (!IsFleeing) TurnTail();
        _fleeSeconds = WildlifeConfig.DeerFleeSeconds;
    }

    // A new flight picks its own veer and drops whatever clip was playing
    private void TurnTail()
    {
        var spread = WildlifeConfig.DeerFleeVeerDegrees * (MathF.PI / 180f);
        _veer = (Random.Shared.NextSingle() * 2f - 1f) * spread;
        Animation.CutAction();
    }
}
