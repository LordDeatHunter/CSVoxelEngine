using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The wind seed of the sky's meadows: a tufted seed riding the air between the islands, slowly, never landing. Not
/// much of an animal, but it lives by the critters' rules (<see cref="FlyingCritter"/>: one hit point, harmless).
/// Main thread only.
/// </summary>
public sealed class WindSeed(EntityType type, Vector3 position, bool spawnIn = true)
    : FlyingCritter(type, position, Tuning, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/wind_seed.json</c>).</summary>
    public const string EntityName = "wind_seed";

    /// <summary>How it drifts.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.WindSeedCruiseSpeed, WildlifeConfig.WindSeedVerticalSpeed, WildlifeConfig.WindSeedAcceleration,
        WildlifeConfig.WindSeedHoverMinBlocks, WildlifeConfig.WindSeedHoverMaxBlocks,
        WildlifeConfig.WindSeedMinClearanceBlocks, WildlifeConfig.WindSeedBobBlocks, WildlifeConfig.WindSeedBobHz);

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.WindSeed;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.WindSeedHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.WindSeedHalfExtent;

    /// <inheritdoc />
    protected override bool Perches => false;

    // No squish for a seed
    /// <inheritdoc />
    public override string? HitSoundGroup => null;

    /// <inheritdoc />
    public override string? DeathSoundGroup => null;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateFlyer(type, "WindSeed");
}
