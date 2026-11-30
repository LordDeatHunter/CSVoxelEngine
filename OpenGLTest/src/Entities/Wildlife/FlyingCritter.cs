using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// A small flying critter (a firefly, a butterfly): one hit point (its entity file), never noticing anybody, so it
/// only ever drifts about between wander points at its own <see cref="FlightTuning"/>, low over the ground, and never
/// perches; a species may be drawn somewhere instead (<see cref="Lure"/>: a moth to a light). It keeps its species' <see cref="Hours"/> (<see cref="WildlifeSpecies.HoursOf"/>). Its model needs only
/// the flyer's groups and the idle and fly clips. Main thread only.
/// </summary>
public abstract class FlyingCritter(EntityType type, Vector3 position, FlightTuning flight, bool spawnIn)
    : FlyingAnimal(type, position, flight, spawnIn)
{
    /// <summary>The drawn body's height and half width (the species table's, <see cref="WildlifeSpecies.HeightOf"/>):
    /// the model is authored larger and drawn at its entity file's scale, which is divided out here.</summary>
    protected abstract float DrawnHeight { get; }

    /// <inheritdoc cref="DrawnHeight" />
    protected abstract float DrawnHalfWidth { get; }

    /// <inheritdoc />
    protected sealed override float BaseBodyHeight => DrawnHeight / Type.Scale;

    /// <inheritdoc />
    protected sealed override float BaseBodyHalfWidth => DrawnHalfWidth / Type.Scale;

    /// <summary>When it is about.</summary>
    public CritterHours Hours => WildlifeSpecies.HoursOf(Kind);

    /// <inheritdoc />
    public override string? HitSoundGroup => SfxLibrary.BugSquishGroup;

    /// <inheritdoc />
    public override string? DeathSoundGroup => SfxLibrary.BugSquishGroup;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.CritterShoveSpeed;

    /// <inheritdoc />
    public override string AttackClip => EntityAnimator.IdleClip;

    /// <inheritdoc />
    protected override (string Idle, string Move) GroundClips => (EntityAnimator.IdleClip, EntityAnimator.FlyClip);

    /// <inheritdoc />
    protected override (string Idle, string Move) AirClips(bool chasing) => (EntityAnimator.IdleClip, EntityAnimator.FlyClip);

    // It never perches, so neither action is ever started
    /// <inheritdoc />
    protected override int TakeoffAction => 0;

    /// <inheritdoc />
    protected override int LandAction => 0;

    /// <summary>Throws, naming the model file, unless the model has the flyer's groups and its idle and fly clips.</summary>
    protected static void ValidateFlyer(EntityType type, string kind)
    {
        EntityContract.RequireParts(type, kind, EntityContract.HumanoidParts);
        EntityContract.RequireClip(type, kind, EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, kind, EntityAnimator.FlyClip);
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) => false;

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => true;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <summary>Where something draws it this frame instead of its wander point (a light it circles), or null:
    /// nothing, by default. Asked once a frame, on the authoritative side.</summary>
    protected virtual Vector3? Lure(float deltaTime, ChunkManager chunks) => null;

    // Drawn somewhere it flies at its full speed; wandering, at the stroll every mob keeps
    /// <inheritdoc />
    protected override void FlyToward(IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (Lure(deltaTime, chunks) is { } lure) Fly(lure, chasing: false, MoveFactor, deltaTime, chunks);
        else Fly(wander, chasing: false, MobConfig.MobWanderSpeedFactor * MoveFactor, deltaTime, chunks);
    }
}
