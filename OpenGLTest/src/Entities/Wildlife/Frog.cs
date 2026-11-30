using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The frogs, two species of one hop (the walk clip is a run of hops), critters of one hit point
/// (<see cref="Critter"/>): the <b>frog</b> of the waterside and of the whole damp jungle, at any hour, and the
/// <b>dart frog</b> of the jungle, in warning colors, whose skin is its <see cref="TouchEffect"/>: venom for whoever
/// walks into it barefoot or strikes it bare-handed. Main thread only.
/// </summary>
public sealed class Frog(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.FrogWalkSpeed, spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string FrogName = "frog";

    /// <inheritdoc cref="FrogName" />
    public const string DartName = "dart_frog";

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <inheritdoc />
    public override string? TouchEffect => kind == WildlifeKind.DartFrog ? Centipede.VenomEffect : null;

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
