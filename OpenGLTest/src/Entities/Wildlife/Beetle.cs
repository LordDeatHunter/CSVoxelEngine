using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The beetle: a slow scarab that trundles over the sand, the savanna and the woodland floor by day
/// (<see cref="CritterHours.Day"/>). A passive critter of one hit point (<see cref="Critter"/>). Main thread only.
/// </summary>
public sealed class Beetle(EntityType type, Vector3 position, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.BeetleWalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/beetle.json</c>).</summary>
    public const string EntityName = "beetle";

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Beetle;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.BeetleHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.BeetleHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.BeetleWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.BeetleJumpSpeed;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "Beetle");
}
