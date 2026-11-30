using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The beetles, five species of one walk: the <b>beetle</b> that trundles over the sand, the savanna and the
/// woodland floor by day; the <b>scarab</b> of the desert, whose shell glints; the <b>cinder beetle</b> of the
/// Charred land and the magma caves, black with glowing cracks; the <b>dung beetle</b> of the savanna, which rolls
/// its ball ahead of it walking backward (its model's doing: the body is authored facing its ball); and the tiny
/// <b>ladybug</b> of the woods. Passive critters of one hit point (<see cref="Critter"/>). Main thread only.
/// </summary>
public sealed class Beetle(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Critter(type, position, WalkSpeedOf(kind), spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string BeetleName = "beetle";

    /// <inheritdoc cref="BeetleName" />
    public const string ScarabName = "scarab";

    /// <inheritdoc cref="BeetleName" />
    public const string CinderName = "cinder_beetle";

    /// <inheritdoc cref="BeetleName" />
    public const string DungName = "dung_beetle";

    /// <inheritdoc cref="BeetleName" />
    public const string LadybugName = "ladybug";

    /// <summary>The drawn body height of <paramref name="kind"/>: the cinder beetle is the big one, the ladybug
    /// the tiny one.</summary>
    public static float HeightOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.CinderBeetle => WildlifeConfig.CinderBeetleHeight,
        WildlifeKind.Ladybug => WildlifeConfig.LadybugHeight,
        _ => WildlifeConfig.BeetleHeight,
    };

    /// <summary>Half the drawn body's horizontal edge for <paramref name="kind"/>.</summary>
    public static float HalfExtentOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.CinderBeetle => WildlifeConfig.CinderBeetleHalfExtent,
        WildlifeKind.Ladybug => WildlifeConfig.LadybugHalfExtent,
        _ => WildlifeConfig.BeetleHalfExtent,
    };

    // The ladybug scuttles, the dung beetle is slowed by its ball
    private static float WalkSpeedOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Ladybug => WildlifeConfig.LadybugWalkSpeed,
        WildlifeKind.DungBeetle => WildlifeConfig.DungBeetleWalkSpeed,
        _ => WildlifeConfig.BeetleWalkSpeed,
    };

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <inheritdoc />
    protected override float DrawnHeight => HeightOf(kind);

    /// <inheritdoc />
    protected override float DrawnHalfWidth => HalfExtentOf(kind);

    /// <inheritdoc />
    protected override float WalkSpeed => WalkSpeedOf(kind);

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.BeetleJumpSpeed;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "Beetle");
}
