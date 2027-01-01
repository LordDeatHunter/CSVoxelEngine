using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The butterfly: a fluttering, bobbing flyer of the flowering lands by day (<see cref="CritterHours.Day"/>). A passive
/// critter of one hit point (<see cref="FlyingCritter"/>). Main thread only.
/// </summary>
public sealed class Butterfly(EntityType type, Vector3 position, bool spawnIn = true)
    : FlyingCritter(type, position, Tuning, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/butterfly.json</c>).</summary>
    public const string EntityName = "butterfly";

    /// <summary>How it flies: an erratic flutter, bobbing quickly.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.ButterflyCruiseSpeed, WildlifeConfig.ButterflyVerticalSpeed, WildlifeConfig.ButterflyAcceleration,
        WildlifeConfig.ButterflyHoverMinBlocks, WildlifeConfig.ButterflyHoverMaxBlocks,
        WildlifeConfig.ButterflyMinClearanceBlocks, WildlifeConfig.ButterflyBobBlocks, WildlifeConfig.ButterflyBobHz);

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Butterfly;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.ButterflyHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.ButterflyHalfExtent;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateFlyer(type, "Butterfly");
}
