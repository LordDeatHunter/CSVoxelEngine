using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The firefly: a tiny beetle whose lantern (the tip of its abdomen) glows (its entity file's emissive mask), drifting
/// in slow swarms low over the woods and meadows by night (<see cref="CritterHours.Night"/>). A passive critter of one
/// hit point (<see cref="FlyingCritter"/>). Main thread only.
/// </summary>
public sealed class Firefly(EntityType type, Vector3 position, bool spawnIn = true)
    : FlyingCritter(type, position, Tuning, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/firefly.json</c>).</summary>
    public const string EntityName = "firefly";

    /// <summary>How it flies: slowly, bobbing, low over the ground.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.FireflyCruiseSpeed, WildlifeConfig.FireflyVerticalSpeed, WildlifeConfig.FireflyAcceleration,
        WildlifeConfig.FireflyHoverMinBlocks, WildlifeConfig.FireflyHoverMaxBlocks, WildlifeConfig.FireflyMinClearanceBlocks,
        WildlifeConfig.FireflyBobBlocks, WildlifeConfig.FireflyBobHz);

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Firefly;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.FireflyHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.FireflyHalfExtent;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateFlyer(type, "Firefly");
}
