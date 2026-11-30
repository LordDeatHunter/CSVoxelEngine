using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The hummingbird of the jungle days: it hovers at a flower, darts to the next and hovers again
/// (<see cref="NectarVisit"/>), and with nothing in bloom about it hovers and darts all the same. It never lands. A
/// passive critter of one hit point (<see cref="FlyingCritter"/>). Main thread only.
/// </summary>
public sealed class Hummingbird(EntityType type, Vector3 position, bool spawnIn = true)
    : FlyingCritter(type, position, Tuning, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/hummingbird.json</c>).</summary>
    public const string EntityName = "hummingbird";

    /// <summary>How it flies: fast, and quick to stop and start.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.HummingbirdCruiseSpeed, WildlifeConfig.HummingbirdVerticalSpeed,
        WildlifeConfig.HummingbirdAcceleration, WildlifeConfig.HummingbirdHoverMinBlocks,
        WildlifeConfig.HummingbirdHoverMaxBlocks, WildlifeConfig.HummingbirdMinClearanceBlocks,
        WildlifeConfig.HummingbirdBobBlocks, WildlifeConfig.HummingbirdBobHz);

    private readonly NectarVisit _visit = new();

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Hummingbird;

    /// <summary>The cell of the flower it hovers at, or null.</summary>
    public (int X, int Y, int Z)? Flower => _visit.Flower;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.HummingbirdHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.HummingbirdHalfExtent;

    /// <inheritdoc />
    protected override bool Perches => false;

    /// <inheritdoc />
    protected override Vector3? Lure(float deltaTime, ChunkManager chunks) => _visit.Tick(Position, deltaTime, chunks);

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateFlyer(type, "Hummingbird");
}
