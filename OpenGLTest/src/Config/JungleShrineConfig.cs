namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the jungle shrines (<see cref="VoxelEngine.WorldGen.Shrines.JungleShrinePlacement"/>): a stepped shrine in the
/// surface jungle, the short dungeon winding down from it and the shrine it comes out by in the underground jungle.
/// Lengths are blocks.
/// </summary>
public static class JungleShrineConfig
{
    /// <summary>Whether worldgen builds them at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("JungleShrines");

    // --- Where they stand (JungleShrinePlacement, ShrinePlanner) ---

    /// <summary>One shrine at most to a square of this many halls of the underground jungle to a side. The halls of its
    /// outer ring are left out, so everything a shrine builds stays inside its own square.</summary>
    public const int CellHalls = 10;
    public const int CellBlocks = CellHalls * UnderJungleConfig.CellSize;

    public const int SiteCacheCapacity = 256;
    public const int SiteCacheGenerations = 4;

    /// <summary>How far the shrine keeps from the world's spawn.</summary>
    public const int SpawnClear = 96;

    /// <summary>How many squares out <c>/locate</c> looks.</summary>
    public const int LocateRings = 8;

    /// <summary>The places along a hall's walls that are tried for the lower shrine, blocks apart, and how many ways up are
    /// tried from each.</summary>
    public const int GateStep = 7;
    public const int GateReach = 42;
    public const int WaysPerGate = 12;

    /// <summary>A square with fewer halls than this under real jungle is a jungle's rim and gets no shrine.</summary>
    public const int MinHalls = 4;

    /// <summary>How many halls of a square are tried before it is left without a shrine.</summary>
    public const int HallsTried = 10;

    /// <summary>How far from the lower shrine the level ground the way climbs to may lie, and how many such places are
    /// looked for.</summary>
    public const int AimReach = 144;
    public const int Aims = 4;

    /// <summary>Open cells wanted over the ground in front of the lower shrine, and how many columns must be walkable
    /// from it.</summary>
    public const int GateHeadroom = 8;
    public const int GateWalkColumns = 260;

    /// <summary>The most the ground may differ under the upper shrine, and how far round it the land is eased to its level.</summary>
    public const int MaxGroundSpread = 9;
    public const int GroundBlend = 10;

    // --- The way down (ShrineRoute) ---

    /// <summary>The length of one straight run of stairs.</summary>
    public const int MinRun = 13;
    public const int MaxRun = 24;

    /// <summary>The longest last run, up into the shrine, and the most rise it is left with.</summary>
    public const int MaxLastRun = 30;

    /// <summary>Rock wanted between the way and the ground or the river over it.</summary>
    public const int Cover = 4;

    /// <summary>How deep a river or lake is taken to lie under its surface.</summary>
    public const int WaterBedDepth = 14;

    // --- The puzzle (ShrineNumbers, Simulation/Shrines) ---

    /// <summary>The fewest stones lying in a wrong bowl at the start.</summary>
    public const int MinMisplaced = 3;

    /// <summary>Seconds between two rows of the doors sinking into the floor.</summary>
    public const float DoorRowSeconds = 0.55f;

    /// <summary>Seconds one heave at the lower door's bolt takes; clicks before it is over do nothing.</summary>
    public const float HeaveSeconds = 0.6f;

    // --- Its simulation (JungleShrineManager) ---

    public const float ScanSeconds = 1.5f;

    /// <summary>How near a player has to come for a room's beasts to stir.</summary>
    public const float WakeBlocks = 11f;
}
