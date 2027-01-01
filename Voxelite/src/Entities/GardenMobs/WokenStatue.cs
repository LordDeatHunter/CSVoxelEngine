using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Guarding;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The woken statue: an ordinary mossy statue of the Lost Garden until a player comes near, strikes it or its room calls it
/// (<see cref="GardenMob.Wake"/>); then it cracks loose, steps down and swings slow, heavy stone fists: one fist in front of
/// it (<c>melee</c>), or now and then both on the ground around it (<c>slam</c>). It commits to a blow, never turning after
/// a player who steps round it. Arrows glance off it and fire does it nothing (its entity file's <c>arrowProof</c> and
/// <c>effectProof</c>); it crumbles into rubble. Main thread only.
/// </summary>
public sealed class WokenStatue : GardenMob
{
    /// <summary>The entity file name (<c>assets/data/entities/woken_statue.json</c>).</summary>
    public const string EntityName = "woken_statue";

    public const string MeleeClip = "melee";
    public const string SlamClip = "slam";

    /// <summary>Timeline event at which the stone cracks (the wake and the death).</summary>
    public const string CrackEvent = "crack";

    /// <summary>Timeline event on the wake clip at which it steps off its spot.</summary>
    public const string StepEvent = "step";

    // The attack variants: the fist and the slam
    private const int MeleeVariant = 0;
    private const int SlamVariant = 1;

    private float _meleeCooldown;
    private float _slamCooldown = GardenMobConfig.StatueSlamFirstDelaySeconds;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">The body center it stands at.</param>
    /// <param name="spawnIn">Plays the spawn pop; false starts settled.</param>
    public WokenStatue(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, GardenMobConfig.StatueWalkClipSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override float ShoveSpeed => GardenMobConfig.StatueShoveSpeed;

    /// <inheritdoc />
    public override float WakeRadius => GardenMobConfig.StatueWakeRadius;

    /// <inheritdoc />
    public override float DeathSeconds => GardenMobConfig.StatueDeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenMobConfig.StatueHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenMobConfig.StatueHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => GardenMobConfig.StatueWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => GardenMobConfig.StatueJumpSpeed;

    /// <inheritdoc />
    protected override bool FacesTarget => !IsMidAttack;

    /// <inheritdoc />
    public override string AttackClip => MeleeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == SlamVariant ? SlamClip : MeleeClip;

    /// <summary>Whether the blow under way is the slam of both fists.</summary>
    public bool IsSlam => CurrentVariant == SlamVariant;

    /// <summary>Whether the blow under way lands on a player whose eye is at <paramref name="eye"/>: the slam on everybody
    /// on the ground around it, the fist on whoever still stands in front of it.</summary>
    public bool StrikeReaches(Vector3 eye) => IsSlam
        ? MobTargets.InShockwave(Feet, eye, GardenMobConfig.StatueSlamRadius, GardenMobConfig.StatueSlamHeight)
        : MobTargets.InMeleeReach(Position, eye, GardenMobConfig.StatueMeleeReach)
          && MobGuard.FromFront(Position, Forward, eye, GardenMobConfig.StatueMeleeHalfAngleDegrees);

    /// <inheritdoc />
    protected override string[] ShownEvents { get; } = [CrackEvent, StepEvent];

    /// <inheritdoc />
    protected override string[] ActedEvents { get; } = [ImpactEvent];

    /// <inheritdoc />
    protected override GardenCue CueOf(string eventName) => eventName switch
    {
        CrackEvent => GardenCue.Crack,
        StepEvent => GardenCue.Step,
        ImpactEvent => IsSlam ? GardenCue.Slam : GardenCue.Swing,
        _ => GardenCue.None,
    };

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _meleeCooldown = MathF.Max(0f, _meleeCooldown - scaledDelta);
        if (!IsDormant) _slamCooldown = MathF.Max(0f, _slamCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        var inReach = MobTargets.InMeleeReach(Position, target.Eye, GardenMobConfig.StatueMeleeReach);
        if (inReach && _meleeCooldown <= 0f)
        {
            var slam = _slamCooldown <= 0f && dist <= GardenMobConfig.StatueSlamTriggerReach;
            StartAttack(slam ? SlamVariant : MeleeVariant);
            _meleeCooldown = GardenMobConfig.StatueMeleeCooldownSeconds;
            if (slam) _slamCooldown = GardenMobConfig.StatueSlamCooldownSeconds;
            return Vector3.Zero;
        }
        return dist <= GardenMobConfig.StatueStandoffBlocks ? Vector3.Zero : toward;
    }

    /// <summary>Throws, naming the model file, unless the model has the statue figure's parts, its sleep and wake clips,
    /// both blows with their impact event and the spawn clip.</summary>
    public static void ValidateContent(EntityType type) =>
        RequireModel(type, "Woken statue", ["Torso", "Head", "Eyes", "ArmR", "ArmL", "ForearmR", "ForearmL", "LegR", "LegL"],
            (SleepClip, []), (EntityAnimator.WalkClip, []), (WakeClip, [CrackEvent, StepEvent]), (MeleeClip, [ImpactEvent]),
            (SlamClip, [ImpactEvent]), (SpawnClip, []));
}
