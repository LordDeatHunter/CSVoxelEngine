using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife.Perching;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The shy birds, four species of one habit, each a proper animal (a few hit points, feathers for loot) that never
/// fights: the <b>owl</b> of the taiga's spruce crowns, the <b>seagull</b> of the beaches, a thief of loose items
/// like the crow (<see cref="IItemThief"/>), the <b>parrot</b> of the jungle, which comes in pairs, and the
/// <b>duck</b> of the waterside, which comes down on the water in a small raft and paddles about there. Left alone
/// one flies about and comes down to rest (<see cref="FlyingAnimal"/>: on a wire, in a tree or on open water, when its
/// species likes one). Whoever a hit could hurt within its <see cref="BirdTuning.FleeRangeBlocks"/> puts it to
/// flight: it takes off and flies straight away from them, fast, and keeps going while they keep near; a blow does
/// the same for <see cref="WildlifeConfig.BirdAlarmSeconds"/>. Main thread only.
/// </summary>
public sealed class Bird(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : FlyingAnimal(type, position, TuningOf(kind).Flight, spawnIn), IItemThief
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string OwlName = "owl";

    /// <inheritdoc cref="OwlName" />
    public const string SeagullName = "seagull";

    /// <inheritdoc cref="OwlName" />
    public const string ParrotName = "parrot";

    /// <inheritdoc cref="OwlName" />
    public const string DuckName = "duck";

    public const string TakeoffClip = "takeoff";
    public const string LandClip = "land";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int TakeoffActionIndex = 0;
    private const int LandActionIndex = 1;

    private readonly BirdTuning _tuning = TuningOf(kind);
    private readonly PrizeErrand _errand = new(WildlifeConfig.BirdThiefReach, WildlifeConfig.BirdThiefCooldownSeconds);
    private float _alarmSeconds;

    /// <summary>The numbers of <paramref name="kind"/> (<see cref="WildlifeConfig"/>).</summary>
    public static BirdTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Owl => WildlifeConfig.OwlTuning,
        WildlifeKind.Seagull => WildlifeConfig.SeagullTuning,
        WildlifeKind.Parrot => WildlifeConfig.ParrotTuning,
        WildlifeKind.Duck => WildlifeConfig.DuckTuning,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a bird"),
    };

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether a blow still has it fleeing whoever is about.</summary>
    public bool IsAlarmed => _alarmSeconds > 0f;

    /// <inheritdoc />
    protected override float BaseBodyHeight => _tuning.Height / Type.Scale;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => _tuning.HalfExtent / Type.Scale;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.BirdShoveSpeed;

    /// <inheritdoc />
    public override string AttackClip => TakeoffClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == LandActionIndex ? LandClip : TakeoffClip;

    /// <inheritdoc />
    protected override (string Idle, string Move) GroundClips => (EntityAnimator.IdleClip, EntityAnimator.IdleClip);

    /// <inheritdoc />
    protected override (string Idle, string Move) AirClips(bool chasing) => (EntityAnimator.FlyClip, EntityAnimator.FlyClip);

    /// <inheritdoc />
    protected override int TakeoffAction => TakeoffActionIndex;

    /// <inheritdoc />
    protected override int LandAction => LandActionIndex;

    // It flees: its heading is its flight's, never the one it flees from
    /// <inheritdoc />
    protected override bool FacesTarget => false;

    /// <inheritdoc />
    public ItemDrop? Prize => _errand.Prize;

    /// <inheritdoc />
    public bool WantsPrize =>
        _tuning.ThiefRangeBlocks > 0f && Prize == null && _errand.Rested && !IsAlarmed && !IsFrightened && !IsDying && !IsDrowsy;

    /// <inheritdoc />
    public bool HoldsToPrize => !IsAlarmed;

    /// <inheritdoc />
    public float ThiefRangeBlocks => _tuning.ThiefRangeBlocks;

    /// <inheritdoc />
    public bool PrizeInReach => _errand.InReach(Position);

    /// <inheritdoc />
    public void SetPrize(ItemDrop? drop) => _errand.Set(drop);

    /// <inheritdoc />
    public void FinishErrand() => _errand.Finish();

    /// <inheritdoc />
    protected override Vector3? Errand => Prize?.Position;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and the idle, fly, takeoff
    /// and land clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "Bird", EntityContract.HumanoidParts);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, EntityAnimator.FlyClip, TakeoffClip, LandClip])
            EntityContract.RequireClip(type, "Bird", clip);
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0) return;
        _alarmSeconds = WildlifeConfig.BirdAlarmSeconds;
        _errand.Set(null);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        var range = IsAlarmed ? WildlifeConfig.BirdAlarmRangeBlocks : _tuning.FleeRangeBlocks;
        return NearestThreatSquared(targets) <= range * range;
    }

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune;

    /// <summary>Whether the species comes down on water and paddles there (the duck).</summary>
    public bool Floats => _tuning.PaddleSpeed > 0f;

    /// <inheritdoc />
    protected override bool LandsOnWater => Floats;

    /// <inheritdoc />
    protected override float PerchedSpeed => _tuning.PaddleSpeed;

    /// <inheritdoc />
    protected override Vector3? ChoosePerchSpot(ChunkManager chunks) => Floats ? PerchSearch.Water(chunks, Position) : null;

    /// <inheritdoc />
    protected override bool LikesWires => _tuning.WirePerch;

    /// <inheritdoc />
    protected override bool LikesTrees => _tuning.TreePerch;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _alarmSeconds = MathF.Max(0f, _alarmSeconds - scaledDelta);
        _errand.Tick(scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <inheritdoc />
    protected override void FlyToward(IMobTarget? target, Vector3? goal, float deltaTime, ChunkManager chunks)
    {
        if (target != null)
        {
            Fly(FleeGoal(Position, target.Eye, HoverHeight), chasing: true,
                WildlifeConfig.BirdFleeSpeedFactor * MoveFactor, deltaTime, chunks);
            return;
        }

        // Down to a prize it flies low and straight; to a perch or a stroll it ambles
        if (Prize != null)
        {
            Fly(goal, chasing: true, MoveFactor, deltaTime, chunks);
            return;
        }

        Fly(goal, chasing: false, (goal == null ? 1f : MobConfig.MobWanderSpeedFactor) * MoveFactor, deltaTime, chunks);
    }

    /// <summary>Where a bird at <paramref name="position"/> flees a threat whose eye is at <paramref name="threatEye"/>:
    /// <see cref="WildlifeConfig.BirdFleeLeadBlocks"/> straight away from them along the ground, and
    /// <paramref name="lift"/> above their head (never lower than it already flies).</summary>
    public static Vector3 FleeGoal(Vector3 position, Vector3 threatEye, float lift)
    {
        var away = new Vector3(position.X - threatEye.X, 0f, position.Z - threatEye.Z);
        away = away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : Vector3.UnitX;
        var goal = position + away * WildlifeConfig.BirdFleeLeadBlocks;
        goal.Y = MathF.Max(position.Y, threatEye.Y + lift);
        return goal;
    }
}
