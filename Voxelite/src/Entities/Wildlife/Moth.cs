using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The moths, four species on one rig: the <b>moth</b> of the night, which gathers at torches, lamps and burning
/// stations; the <b>ember moth</b> of the Charred province, whose wings glow and which any glow draws, lava and fire
/// too; the <b>frost moth</b> of the frozen caves, pale and glowing, drawn the same way; and the <b>ash moth</b> of
/// hell's ashlands, which drifts in slow clouds and heeds no light. Passive critters of one hit point
/// (<see cref="FlyingCritter"/>); what draws them is the shared <see cref="LightLure"/>. Main thread only.
/// </summary>
public sealed class Moth : FlyingCritter
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string MothName = "moth";

    /// <inheritdoc cref="MothName" />
    public const string EmberName = "ember_moth";

    /// <inheritdoc cref="MothName" />
    public const string FrostName = "frost_moth";

    /// <inheritdoc cref="MothName" />
    public const string AshName = "ash_moth";

    private readonly WildlifeKind _kind;
    private readonly LightLure _lure;

    /// <summary>A moth of species <paramref name="kind"/> with its body center at <paramref name="position"/>.</summary>
    public Moth(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
        : base(type, position, TuningOf(kind), spawnIn)
    {
        _kind = kind;
        _lure = new LightLure(DrawOf(kind));
    }

    /// <summary>How <paramref name="kind"/> flies: a quick flutter, or the ash moth's slow drift.</summary>
    public static FlightTuning TuningOf(WildlifeKind kind) => kind == WildlifeKind.AshMoth
        ? new FlightTuning(WildlifeConfig.AshMothCruiseSpeed, WildlifeConfig.AshMothVerticalSpeed,
            WildlifeConfig.MothAcceleration, WildlifeConfig.MothHoverMinBlocks, WildlifeConfig.MothHoverMaxBlocks,
            WildlifeConfig.MothMinClearanceBlocks, WildlifeConfig.AshMothBobBlocks, WildlifeConfig.AshMothBobHz)
        : new FlightTuning(WildlifeConfig.MothCruiseSpeed, WildlifeConfig.MothVerticalSpeed,
            WildlifeConfig.MothAcceleration, WildlifeConfig.MothHoverMinBlocks, WildlifeConfig.MothHoverMaxBlocks,
            WildlifeConfig.MothMinClearanceBlocks, WildlifeConfig.MothBobBlocks, WildlifeConfig.MothBobHz);

    /// <summary>Which lights draw <paramref name="kind"/>: the moth only man-made ones, the ember and frost moths
    /// anything that glows, the ash moth none (and no other species any).</summary>
    public static LightDraw DrawOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Moth => LightDraw.ManMade,
        WildlifeKind.EmberMoth or WildlifeKind.FrostMoth => LightDraw.Any,
        _ => LightDraw.None,
    };

    /// <inheritdoc />
    public override WildlifeKind Kind => _kind;

    /// <summary>The cell of the light it circles, or null while it only wanders.</summary>
    public (int X, int Y, int Z)? Light => _lure.Light;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.MothHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.MothHalfExtent;

    /// <inheritdoc />
    protected override Vector3? Lure(float deltaTime, ChunkManager chunks) => _lure.Tick(Position, deltaTime, chunks);

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateFlyer(type, "Moth");
}
