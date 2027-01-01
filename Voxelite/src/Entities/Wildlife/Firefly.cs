using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The glowing flies, two species on one rig whose lantern (the tip of the abdomen) glows (the entity file's emissive
/// mask): the <b>firefly</b>, drifting in slow swarms low over the woods and meadows by night
/// (<see cref="CritterHours.Night"/>), and the <b>ember fly</b> of hell's magma caverns, red and rising high like
/// sparks at any hour. Passive critters of one hit point (<see cref="FlyingCritter"/>). Main thread only.
/// </summary>
public sealed class Firefly(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : FlyingCritter(type, position, TuningOf(kind), spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string FireflyName = "firefly";

    /// <inheritdoc cref="FireflyName" />
    public const string EmberName = "ember_fly";

    /// <summary>How <paramref name="kind"/> flies: the firefly slowly, bobbing, low over the ground; the ember fly
    /// quicker and far higher.</summary>
    public static FlightTuning TuningOf(WildlifeKind kind) => kind == WildlifeKind.EmberFly
        ? new FlightTuning(WildlifeConfig.EmberFlyCruiseSpeed, WildlifeConfig.EmberFlyVerticalSpeed,
            WildlifeConfig.FireflyAcceleration, WildlifeConfig.EmberFlyHoverMinBlocks,
            WildlifeConfig.EmberFlyHoverMaxBlocks, WildlifeConfig.FireflyMinClearanceBlocks,
            WildlifeConfig.EmberFlyBobBlocks, WildlifeConfig.EmberFlyBobHz)
        : new FlightTuning(WildlifeConfig.FireflyCruiseSpeed, WildlifeConfig.FireflyVerticalSpeed,
            WildlifeConfig.FireflyAcceleration, WildlifeConfig.FireflyHoverMinBlocks,
            WildlifeConfig.FireflyHoverMaxBlocks, WildlifeConfig.FireflyMinClearanceBlocks,
            WildlifeConfig.FireflyBobBlocks, WildlifeConfig.FireflyBobHz);

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.FireflyHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.FireflyHalfExtent;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateFlyer(type, "Firefly");
}
