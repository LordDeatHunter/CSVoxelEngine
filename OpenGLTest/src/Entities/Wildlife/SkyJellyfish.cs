using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The sky jellyfish: the sea jellyfish's rig grown to twice a player's height and turned to cloud, drifting among
/// the sky islands. It harms nobody and heeds nobody, and a player can stand on its bell (its entity file's
/// <c>platform</c> flag, <see cref="Player.MobPlatforms"/>). It never holds a height: it glides, sinking slowly
/// while it drifts toward its wander point, and when it has sunk below where it is headed (or has glided long
/// enough) it plays <see cref="PulseClip"/>, whose <see cref="ThrustEvent"/> throws it hard upward; the thrust wears
/// off into a slow float up, and then it glides again. It keeps to a band of heights around the one it spawned at
/// (<see cref="Home"/>) and to <see cref="WildlifeConfig.SkyJellyRoamRadiusBlocks"/> of that spot. A blow makes it
/// pulse away at once. Main thread only.
/// </summary>
public sealed class SkyJellyfish : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/sky_jellyfish.json</c>).</summary>
    public const string EntityName = "sky_jellyfish";

    /// <summary>The tentacle throw that propels it.</summary>
    public const string PulseClip = "pulse";

    /// <summary>Timeline event on the pulse clip at which the tentacles' throw lifts it.</summary>
    public const string ThrustEvent = "thrust";

    private static readonly string[] Parts = ["Bell", "BellRim", "Arm1", "Tentacle1"];

    /// <summary>How the sky jellyfish drifts. It has no bob: its pulses are its rise and fall.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.SkyJellyDriftSpeed, WildlifeConfig.SkyJellyVerticalSpeed, WildlifeConfig.SkyJellyAcceleration,
        WildlifeConfig.SkyJellyHoverMinBlocks, WildlifeConfig.SkyJellyHoverMaxBlocks,
        WildlifeConfig.SkyJellyMinClearanceBlocks, 0f, 0f);

    private float _floatLeft;
    private float _glideLeft;
    private bool _startled;

    public SkyJellyfish(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, Tuning.CruiseSpeed, spawnIn, Tuning)
    {
        Home = position;
        _glideLeft = Roll(WildlifeConfig.SkyJellyGlideMinSeconds, WildlifeConfig.SkyJellyGlideMaxSeconds);
    }

    /// <summary>Where it spawned: the center of the ground it roams and the height its band lies around. A save
    /// restore and a client's mirror take the spot they are built at.</summary>
    public Vector3 Home { get; }

    /// <summary>Whether its last pulse still carries it upward (the thrust and the slow float after it) rather
    /// than gliding down.</summary>
    public bool IsRising => _floatLeft > 0f;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.SkyJellyfish;

    /// <inheritdoc />
    public override float BodyHeight => WildlifeConfig.SkyJellyHeight;

    /// <inheritdoc />
    public override float BodyHalfWidth => WildlifeConfig.SkyJellyHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.SkyJellyShoveSpeed;

    /// <inheritdoc />
    protected override string MoveClip => EntityAnimator.SwimClip;

    // A flyer's walk slots only fill the walker's contract: it never walks anywhere
    /// <inheritdoc />
    protected override float WalkSpeed => Tuning.CruiseSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <inheritdoc />
    public override string AttackClip => PulseClip;

    // Its bell stays level under whoever stands on it, and its swim clip follows its drift alone: the thrust
    // is the pulse clip's to show
    /// <inheritdoc />
    protected override bool LeansIntoFlight => false;

    /// <inheritdoc />
    protected override float LocomotionSpeed => new Vector2(Velocity.X, Velocity.Z).Length();

    /// <summary>Throws, naming the model file, unless the model has the bell and its tentacles, the idle and swim
    /// clips and a pulse clip carrying the thrust event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "SkyJellyfish", Parts);
        EntityContract.RequireClip(type, "SkyJellyfish", EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, "SkyJellyfish", EntityAnimator.SwimClip);
        EntityContract.RequireEvent(type, "SkyJellyfish", EntityContract.RequireClip(type, "SkyJellyfish", PulseClip),
            ThrustEvent);
    }

    // Nobody concerns it: it drifts on whoever is near
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) => false;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _startled = true;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <summary>
    /// The lowest height a jellyfish whose home is at <paramref name="homeY"/> glides down to before it pulses,
    /// headed for a point at <paramref name="aimY"/>: that point, but never under its band
    /// (<see cref="WildlifeConfig.SkyJellyRoamDropBlocks"/> below home) nor over it
    /// (<see cref="WildlifeConfig.SkyJellyRoamRiseBlocks"/> above home, where it only glides).
    /// </summary>
    public static float PulseLine(float homeY, float aimY) =>
        Math.Clamp(aimY, homeY - WildlifeConfig.SkyJellyRoamDropBlocks, homeY + WildlifeConfig.SkyJellyRoamRiseBlocks);

    /// <summary>Glides toward its wander point (kept near its home), or floats up on its last pulse, and pulses
    /// when it has sunk far or glided long enough.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (IsDying)
        {
            Fly(null, chasing: false, 1f, deltaTime, chunks);
            return;
        }

        // The throw of the tentacles is the one push it ever gives itself
        if (Animation.ConsumeEvent(ThrustEvent))
        {
            SetVelocity(Velocity with { Y = WildlifeConfig.SkyJellyThrustSpeed });
            _floatLeft = Roll(WildlifeConfig.SkyJellyFloatMinSeconds, WildlifeConfig.SkyJellyFloatMaxSeconds);
            _glideLeft = Roll(WildlifeConfig.SkyJellyGlideMinSeconds, WildlifeConfig.SkyJellyGlideMaxSeconds);
        }

        var ceiling = Home.Y + WildlifeConfig.SkyJellyRoamRiseBlocks;
        _floatLeft = Position.Y > ceiling ? 0f : MathF.Max(0f, _floatLeft - deltaTime);
        if (!IsRising) _glideLeft -= deltaTime;

        Vector3? goal = wander is { } point
            ? FireWisp.Leash(Home, point, WildlifeConfig.SkyJellyRoamRadiusBlocks)
            : null;
        // Whatever is left of a thrust wears off at its own drag, floating or not (one that carried it over its
        // band must not coast on); below that it settles gently into its sink
        var thrusting = Velocity.Y > WildlifeConfig.SkyJellyRiseSpeed;
        var drag = thrusting ? WildlifeConfig.SkyJellyThrustDrag : WildlifeConfig.SkyJellySettleGravity;
        Fly(goal, chasing: false, MoveFactor, deltaTime, chunks,
            (IsRising ? -WildlifeConfig.SkyJellyRiseSpeed : WildlifeConfig.SkyJellySinkSpeed, drag));

        if (IsRising || Animation.IsActionPlaying) return;
        var sunk = Position.Y < PulseLine(Home.Y, FlightAimHeight);
        var rested = _glideLeft <= 0f && Position.Y < ceiling;
        if (!sunk && !rested && !_startled) return;
        _startled = false;
        StartAttack();
    }
}
