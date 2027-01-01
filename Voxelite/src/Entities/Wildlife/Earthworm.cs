using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The earthworm: mined earth now and then turns one up in the hole (<see cref="TurnsUp"/>, a block whose file says
/// <c>worms</c>). It wriggles about where it surfaced, and once it is more than
/// <see cref="WildlifeConfig.EarthwormLeashBlocks"/> from that spot it is gone back into the ground
/// (<see cref="HasStrayed"/>: the manager fades it). Killed, it drops itself (its loot table: the worm item). A
/// critter of one hit point (<see cref="Critter"/>). A worm loaded from a save takes where it lies for its spot.
/// Main thread only.
/// </summary>
public sealed class Earthworm(EntityType type, Vector3 position, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.EarthwormWalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/earthworm.json</c>).</summary>
    public const string EntityName = "earthworm";

    private readonly Vector3 _source = position;

    /// <summary>Whether a mined block of earth turns up a worm for <paramref name="roll"/> (uniform in [0, 1)):
    /// <see cref="WildlifeConfig.EarthwormChance"/> of them do.</summary>
    public static bool TurnsUp(float roll) => roll < WildlifeConfig.EarthwormChance;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Earthworm;

    /// <inheritdoc />
    public override bool HasStrayed =>
        Vector2.DistanceSquared(new Vector2(Position.X, Position.Z), new Vector2(_source.X, _source.Z))
        > WildlifeConfig.EarthwormLeashBlocks * WildlifeConfig.EarthwormLeashBlocks;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.EarthwormHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.EarthwormHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.EarthwormWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "Earthworm");
}
