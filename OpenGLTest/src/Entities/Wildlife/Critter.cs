using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// A small critter of the ground (a beetle, a frog): one hit point (its entity file) and harmless. By default it
/// never notices anybody, so it only ever wanders about; a species with a habit of its own (a shell to withdraw
/// into) overrides what it heeds and decides. It keeps its species' <see cref="Hours"/> (<see cref="WildlifeSpecies.HoursOf"/>). Its
/// model needs only the humanoid groups and the idle and walk clips. Main thread only.
/// </summary>
public abstract class Critter(EntityType type, Vector3 position, float walkSpeed, bool spawnIn)
    : Animal(type, position, walkSpeed, spawnIn)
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

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and its idle and walk clips.</summary>
    protected static void ValidateWalker(EntityType type, string kind)
    {
        EntityContract.RequireParts(type, kind, EntityContract.HumanoidParts);
        EntityContract.RequireClip(type, kind, EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, kind, EntityAnimator.WalkClip);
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
}
