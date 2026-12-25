using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The drift spore: a glowing seedling under a fluffy parachute crown. It drifts quickly sideways round its target at a
/// middle distance, never straight at it, but climbs and sinks only slowly and keeps to the height it was born at
/// (<see cref="GardenMobState.HomeHeight"/>), so it stays inside its room. It fills with warm light (<c>spit</c>) and
/// shoots one seed straight at where its target stands: a target that moves is missed. One the Old Bloom throws out
/// (<see cref="Throw"/>) flies off first. It pops into fluff. Main thread only.
/// </summary>
public sealed class DriftSpore : GardenMob
{
    /// <summary>The entity file name (<c>assets/data/entities/drift_spore.json</c>).</summary>
    public const string EntityName = "drift_spore";

    /// <summary>The seed bolt it shoots: a projectile-only item.</summary>
    public const string SeedItemName = "drift_seed";

    public const string SpitClip = "spit";

    // How far into the spit clip its glow is at its brightest: the release
    private const float GlowPeak = 0.6f;

    private static readonly FlightTuning Drift = new(GardenMobConfig.SporeDriftSpeed, GardenMobConfig.SporeVerticalSpeed,
        GardenMobConfig.SporeAcceleration, GardenMobConfig.SporeHoverMinBlocks, GardenMobConfig.SporeHoverMaxBlocks,
        GardenMobConfig.SporeMinClearanceBlocks, GardenMobConfig.SporeBobBlocks, GardenMobConfig.SporeBobHz);

    private readonly float _homeHeight;
    private float _shotCooldown = GardenMobConfig.SporeFirstShotDelaySeconds;
    private Vector3 _aimAt;
    private Vector3? _driftGoal;
    private float _driftLeft;
    private (Vector3 Origin, Vector3 Velocity)? _shot;
    private Vector3 _throw;
    private float _throwLeft;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">The body center it floats at.</param>
    /// <param name="homeHeight">The body-center height it keeps to; null for the height of
    /// <paramref name="position"/>.</param>
    /// <param name="spawnIn">Plays the spawn pop; false starts settled.</param>
    public DriftSpore(EntityType type, Vector3 position, float? homeHeight = null, bool spawnIn = true)
        : base(type, position, GardenMobConfig.SporeFlyClipSpeed, spawnIn, Drift)
    {
        _homeHeight = homeHeight ?? position.Y;
    }

    /// <inheritdoc />
    public override GardenMobState State => new(HomeHeight: _homeHeight);

    /// <inheritdoc />
    public override float ShoveSpeed => GardenMobConfig.SporeShoveSpeed;

    /// <inheritdoc />
    public override float DeathSeconds => GardenMobConfig.SporeDeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenMobConfig.SporeHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenMobConfig.SporeHalfExtent;

    /// <inheritdoc />
    /// <remarks>It flies (<see cref="GardenMobConfig.SporeDriftSpeed"/>); it has no walk.</remarks>
    protected override float WalkSpeed => 0f;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <inheritdoc />
    public override string AttackClip => SpitClip;

    /// <inheritdoc />
    protected override string[] ActedEvents { get; } = [ReleaseEvent];

    /// <inheritdoc />
    protected override GardenCue CueOf(string eventName) =>
        eventName == ReleaseEvent ? GardenCue.Shoot : GardenCue.None;

    /// <summary>Where the bolt leaves: the model's face, under the crown.</summary>
    public Vector3 MouthPoint => Position - new Vector3(0f, BodyHeight * 0.28f, 0f) + Forward * BodyHalfWidth;

    /// <inheritdoc />
    public override Vector4 BodyTint
    {
        get
        {
            if (!Animation.IsPlaying(SpitClip)) return Vector4.Zero;
            var progress = Animation.ActionProgress;
            var glow = progress < GlowPeak
                ? MathUtils.SmoothStep(progress / GlowPeak)
                : 1f - MathUtils.SmoothStep((progress - GlowPeak) / (1f - GlowPeak));
            return new Vector4(GardenMobConfig.SporeGlowColor, GardenMobConfig.SporeGlowShare * glow);
        }
    }

    /// <summary>Throws it off at <paramref name="velocity"/>, which dies away over
    /// <see cref="GardenMobConfig.SporeThrownSeconds"/>; then it drifts as ever.</summary>
    internal void Throw(Vector3 velocity)
    {
        _throw = velocity;
        _throwLeft = GardenMobConfig.SporeThrownSeconds;
    }

    /// <summary>True once per shot, at its clip's release: where the bolt leaves and how fast it flies, straight at where
    /// the target stood then.</summary>
    public bool TakeShot(out Vector3 origin, out Vector3 velocity)
    {
        (origin, velocity) = _shot.GetValueOrDefault();
        var due = _shot.HasValue;
        _shot = null;
        return due;
    }

    /// <summary>The body-center height it aims for with a target whose eye is at <paramref name="eyeY"/>: a little over it,
    /// never farther than <see cref="GardenMobConfig.SporeHeightBandBlocks"/> from <paramref name="homeHeight"/>.</summary>
    public static float DriftHeight(float homeHeight, float eyeY) => Math.Clamp(
        eyeY + GardenMobConfig.SporeOverTargetBlocks,
        homeHeight - GardenMobConfig.SporeHeightBandBlocks, homeHeight + GardenMobConfig.SporeHeightBandBlocks);

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _shotCooldown = MathF.Max(0f, _shotCooldown - scaledDelta);

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (target != null) _aimAt = ChestOf(target.Eye);
        if (!TakeEvent(ReleaseEvent)) return;
        var origin = MouthPoint;
        var to = _aimAt - origin;
        if (to.LengthSquared() > 1e-4f)
            _shot = (origin, Vector3.Normalize(to) * GardenMobConfig.SporeShotSpeed);
    }

    /// <inheritdoc />
    /// <remarks>Its way is its own (<see cref="Locomote"/>); this only starts its shot.</remarks>
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_shotCooldown > 0f || dist > GardenMobConfig.SporeShotRange || !SeesTarget(MouthPoint, target, chunks))
            return Vector3.Zero;
        StartAttack();
        _shotCooldown = GardenMobConfig.SporeShotCooldownSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (_throwLeft > 0f && !IsDying)
        {
            Rush(_throw * (_throwLeft / GardenMobConfig.SporeThrownSeconds), deltaTime, chunks);
            _throwLeft -= deltaTime;
            return;
        }

        // The floor rule only keeps its clearance: its height is its home's, whatever the ground below does
        if (target == null)
        {
            _driftGoal = null;
            var stroll = wander ?? Position;
            Fly(stroll with { Y = _homeHeight }, true, GardenMobConfig.SporeIdlePace * MoveFactor, deltaTime, chunks);
            return;
        }

        var goal = DriftToward(target.Eye, deltaTime, chunks) with { Y = DriftHeight(_homeHeight, target.Eye.Y) };
        var pace = Animation.IsPlaying(SpitClip) ? GardenMobConfig.SporeShootingPace : 1f;
        Fly(goal, true, pace * MoveFactor, deltaTime, chunks, faceGoal: false);
    }

    // The point of the ring round the target it is drifting to: kept a moment, then another is rolled
    private Vector3 DriftToward(Vector3 eye, float deltaTime, ChunkManager chunks)
    {
        _driftLeft -= deltaTime;
        if (_driftGoal is { } kept && _driftLeft > 0f
            && new Vector2(kept.X - Position.X, kept.Z - Position.Z).Length() > GardenMobConfig.SporeDriftArriveBlocks)
            return kept;

        _driftLeft = MathUtils.Lerp(GardenMobConfig.SporeDriftMinSeconds, GardenMobConfig.SporeDriftMaxSeconds,
            Random.Shared.NextSingle());
        var goal = Position;
        var bearing = MathF.Atan2(Position.Z - eye.Z, Position.X - eye.X);
        for (var i = 0; i < GardenMobConfig.SporeDriftTries; i++)
        {
            var angle = bearing + MathUtils.ToRadians(GardenMobConfig.SporeDriftTurnDegrees)
                * (Random.Shared.NextSingle() * 2f - 1f);
            var radius = MathUtils.Lerp(GardenMobConfig.SporeRingMinBlocks, GardenMobConfig.SporeRingMaxBlocks,
                Random.Shared.NextSingle());
            var at = new Vector3(eye.X + MathF.Cos(angle) * radius, Position.Y, eye.Z + MathF.Sin(angle) * radius);
            // Only where the way is open: it never presses along a wall, which would lift it over
            if (BlockRaycaster.SegmentHitsBlock(Position, at, chunks)) continue;
            goal = at;
            break;
        }
        _driftGoal = goal;
        return goal;
    }

    /// <summary>Throws, naming the model file, unless the model has the seedling's parts, its fly clip, the spit with its
    /// release and the spawn clip.</summary>
    public static void ValidateContent(EntityType type) =>
        RequireModel(type, "Drift spore", ["Torso", "Stalk", "Fluff0"],
            (EntityAnimator.FlyClip, []), (SpitClip, [ReleaseEvent]), (SpawnClip, []));
}
