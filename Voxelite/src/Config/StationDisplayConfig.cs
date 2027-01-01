namespace VoxelEngine.Config;

/// <summary>
/// Tuning of how stations show what they hold (<c>Rendering/Actors/StationPasses</c>, <c>SmithingPasses</c>): the input
/// lying on a quern's runner stone (<c>Content/Stations/QuernRenderer.InputSeat</c>) and the clay lump turning into the
/// picked piece on a potter's table (<c>Juice/ClayShaping</c>).
/// </summary>
public static class StationDisplayConfig
{
    // --- View test: how far, in blocks, what a station draws can stand out of its cell on any side. Generous: a prop
    // cut off at the screen's edge shows, one drawn just outside it costs nothing ---
    /// <summary>One cell's props: a pile, a cast, a log on a stump, a quern's top.</summary>
    public const float CellReach = 1.5f;
    /// <summary>A power rotor: a windmill's sails turn 2.83 blocks round their cell's middle.</summary>
    public const float RotorReach = 2.5f;
    /// <summary>A kiln or bloomery, measured from its anchor: at most three cells to any side.</summary>
    public const float StructureReach = 3f;

    // --- Quern input: lies flat on the runner stone, as wide as the room between the stone's edge and the handle allows,
    // never narrower than this many blocks so a crowded model still shows it ---
    public const float QuernInputMinAcross = 0.18f;
    // A block input is a solid cube rather than a sprite whose art leaves its corners empty: it shows at this share of
    // the seat, like a dropped block beside a dropped item
    public const float QuernBlockInputScale = 0.7f;

    // --- Clay shaping on a pool station (a potter's table): the lump of clay sits where the piece will be and shrinks
    // as the piece grows out of it, both squashed by every hit and stretching back ---
    /// <summary>Size of the lump of clay being shaped before its first hit, in blocks.</summary>
    public const float LumpSize = 0.3f;
    /// <summary>Size of the shaped piece once done, in blocks.</summary>
    public const float PieceSize = 0.5f;
    /// <summary>The share of its size the piece shows as it first peeks out of the lump.</summary>
    public const float PieceStartScale = 0.15f;
    /// <summary>Seconds one hit takes to settle: the progress eases to its new value, the squash rings down and the
    /// bits fly and land.</summary>
    public const float HitSeconds = 0.45f;
    /// <summary>How far a hit flattens the lump and the piece (a share of their height); they stretch back past it.</summary>
    public const float Squash = 0.38f;
    /// <summary>Squash-and-stretch swings a hit rings down through.</summary>
    public const float SquashCycles = 1.5f;
    /// <summary>Bits of clay a hit throws off.</summary>
    public const int Bits = 5;
    /// <summary>Edge of one bit of clay, in blocks.</summary>
    public const float BitSize = 0.07f;
    /// <summary>Blocks per second a bit flies out sideways at (each bit rolls between half and all of it) and up at.</summary>
    public const float BitSpeed = 0.9f;
    public const float BitLift = 1.3f;
    /// <summary>Blocks per second squared pulling a bit back to the table.</summary>
    public const float BitGravity = 9f;
}
