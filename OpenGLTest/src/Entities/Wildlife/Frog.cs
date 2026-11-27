using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The frog: a small hopper of the waterside (and of the whole damp jungle) at any hour; its walk clip is a run of
/// hops. A passive critter of one hit point (<see cref="Critter"/>). Main thread only.
/// </summary>
public sealed class Frog(EntityType type, Vector3 position, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.FrogWalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/frog.json</c>).</summary>
    public const string EntityName = "frog";

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Frog;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.FrogHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.FrogHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.FrogWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.FrogJumpSpeed;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "Frog");
}
