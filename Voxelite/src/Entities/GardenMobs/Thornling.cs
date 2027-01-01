using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The thornling: a knee-high walking seedpod with thorny arms. Hidden, it is sunk in the ground with only its tuft showing,
/// a bush among bushes, until a player is near, strikes it, or the plant it hides in is cut; one that jumps up calls its
/// pack (the manager's <see cref="GardenMobConfig.ThornlingPackWakeRadius"/>). Awake it rushes, claws (<c>melee</c>) and
/// makes small leaps (<c>leap</c>) that scratch whoever it touches in the air. Quick and fragile. Main thread only.
/// </summary>
public sealed class Thornling : GardenMob
{
    /// <summary>The entity file name (<c>assets/data/entities/thornling.json</c>).</summary>
    public const string EntityName = "thornling";

    public const string MeleeClip = "melee";
    public const string LeapClip = "leap";

    /// <summary>Timeline event on the wake clip at which it bursts out of the ground.</summary>
    public const string BurstEvent = "burst";

    /// <summary>Timeline event on the leap clip at which the body leaves the ground.</summary>
    public const string LeapEvent = "leap";

    // The attack variants: the claw and the leap
    private const int MeleeVariant = 0;
    private const int LeapVariant = 1;

    private float _meleeCooldown;
    private float _leapCooldown;
    // Whether the cell it hides in held a plant when it was first looked at; null until then
    private bool? _covered;
    private float _coverCheck;

    /// <inheritdoc cref="WokenStatue(EntityType, Vector3, bool)"/>
    public Thornling(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, GardenMobConfig.ThornlingRunClipSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override float ShoveSpeed => GardenMobConfig.ThornlingShoveSpeed;

    /// <inheritdoc />
    public override float WakeRadius => GardenMobConfig.ThornlingWakeRadius;

    /// <inheritdoc />
    public override float DeathSeconds => GardenMobConfig.ThornlingDeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenMobConfig.ThornlingHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenMobConfig.ThornlingHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => GardenMobConfig.ThornlingRunSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => GardenMobConfig.ThornlingJumpSpeed;

    /// <inheritdoc />
    public override string AttackClip => MeleeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == LeapVariant ? LeapClip : MeleeClip;

    /// <inheritdoc />
    protected override string[] ShownEvents { get; } = [BurstEvent];

    /// <inheritdoc />
    protected override string[] ActedEvents { get; } = [ImpactEvent, LeapEvent];

    /// <inheritdoc />
    protected override GardenCue CueOf(string eventName) => eventName switch
    {
        BurstEvent => GardenCue.Burst,
        LeapEvent => GardenCue.Leap,
        ImpactEvent => GardenCue.Swing,
        _ => GardenCue.None,
    };

    /// <summary>Whether it is in the air of a leap that has scratched nobody yet.</summary>
    public bool IsLeaping { get; private set; }

    /// <summary>Whether its leap scratches a player whose eye is at <paramref name="eye"/> now: it is in the air and their
    /// bodies touch.</summary>
    public bool LeapTouches(Vector3 eye) =>
        IsLeaping && MobTargets.BodyTouches(eye, Position, BodyHalfHeight + GardenMobConfig.ThornlingLeapTouchBlocks);

    /// <summary>The leap landed on somebody: it scratches nobody else.</summary>
    public void EndLeap() => IsLeaping = false;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _meleeCooldown = MathF.Max(0f, _meleeCooldown - scaledDelta);
        _leapCooldown = MathF.Max(0f, _leapCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        // Off the ground toward the target
        if (!TakeEvent(LeapEvent) || target == null) return;
        var to = new Vector3(target.Eye.X - Position.X, 0f, target.Eye.Z - Position.Z);
        if (to.LengthSquared() < 1e-4f) return;
        SetVelocity(Vector3.Normalize(to) * GardenMobConfig.ThornlingLeapSpeed
                    + new Vector3(0f, GardenMobConfig.ThornlingLeapLift, 0f));
        IsLeaping = true;
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (MobTargets.InMeleeReach(Position, target.Eye, GardenMobConfig.ThornlingMeleeReach))
        {
            if (_meleeCooldown <= 0f)
            {
                StartAttack(MeleeVariant);
                _meleeCooldown = GardenMobConfig.ThornlingMeleeCooldownSeconds;
                return Vector3.Zero;
            }
        }
        // A leap that lands counts as its blow, so it never claws right after one
        else if (_leapCooldown <= 0f && _meleeCooldown <= 0f && IsGrounded
                 && dist >= GardenMobConfig.ThornlingLeapMinBlocks && dist <= GardenMobConfig.ThornlingLeapMaxBlocks
                 && SeesTarget(EyePoint, target, chunks))
        {
            StartAttack(LeapVariant);
            _leapCooldown = GardenMobConfig.ThornlingLeapCooldownSeconds;
            _meleeCooldown = GardenMobConfig.ThornlingMeleeCooldownSeconds;
            return Vector3.Zero;
        }
        return dist <= GardenMobConfig.ThornlingStandoffBlocks ? Vector3.Zero : toward;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (IsDormant) WatchCover(deltaTime, chunks);
        base.Locomote(move, target, wander, deltaTime, chunks);
        if (IsGrounded) IsLeaping = false;
    }

    // Cutting the plant it hides in uncovers it: it jumps up
    private void WatchCover(float deltaTime, ChunkManager chunks)
    {
        _coverCheck -= deltaTime;
        if (_coverCheck > 0f) return;
        _coverCheck = GardenMobConfig.ThornlingCoverCheckSeconds;
        var (x, y, z) = (Feet + new Vector3(0f, 0.1f, 0f)).BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _)) return;
        var plant = MawBody.IsPlant(id);
        _covered ??= plant;
        if (_covered == true && !plant) Wake();
    }

    /// <summary>Throws, naming the model file, unless the model has the seedpod's parts, its sleep and wake clips, the claw
    /// and the leap with their events and the spawn clip.</summary>
    public static void ValidateContent(EntityType type) =>
        RequireModel(type, "Thornling", ["Torso", "Crown", "ArmR", "ArmL", "LegR", "LegL"],
            (SleepClip, []), (EntityAnimator.WalkClip, []), (WakeClip, [BurstEvent]), (MeleeClip, [ImpactEvent]),
            (LeapClip, [LeapEvent]), (SpawnClip, []));
}
