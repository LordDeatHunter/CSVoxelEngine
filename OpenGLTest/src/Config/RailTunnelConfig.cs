namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the old underground railways (<see cref="VoxelEngine.WorldGen.RailTunnels.RailNodes"/>): where their stations
/// sit, which neighbors a line links, how a line runs between them (its level, grade, wander and span length), how its
/// tunnel is dug and propped, how often it is broken, and what the outposts that lead to one roll.
/// </summary>
public static class RailTunnelConfig
{
    /// <summary>Whether worldgen builds the railways at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("RailTunnels");

    /// <summary>The share of outposts whose gallery opens into a railway station, and of those holding a waystone. An
    /// outpost whose station cannot reach a neighbor holds a waystone instead.</summary>
    public const float OutpostStationShare = 0.34f;
    public const float OutpostWaystoneShare = 0.25f;

    /// <summary>The share of railway cells (the outposts' cells, 2^<see cref="OutpostConfig.CellShift"/> blocks) without
    /// an outpost that roll a station of their own.</summary>
    public const float StationChance = 0.5f;

    /// <summary>The share of possible links between two neighboring stations that are dug (an outpost's station always
    /// gets one).</summary>
    public const float LinkChance = 0.55f;

    /// <summary>How far a lone station's center keeps from its cell's edges, blocks.</summary>
    public const int StationMargin = 56;

    /// <summary>The level the lines run at: a smooth field round <see cref="LevelBaseY"/>, <see cref="LevelAmplitude"/>
    /// either way, over a lattice <see cref="LevelSpacing"/> blocks apart.</summary>
    public const float LevelBaseY = -48f;
    public const float LevelAmplitude = 14f;
    public const float LevelSpacing = 640f;

    /// <summary>Ground kept over a station's roof, and over a tunnel's roof all along a line, blocks.</summary>
    public const int StationCover = 12;
    public const int LinkCover = 5;

    /// <summary>How far apart a line's cover, exclusions and level are checked along its path, blocks.</summary>
    public const float CheckStepBlocks = 12f;

    /// <summary>The steepest grade a line climbs (a rider's push still takes a cart up it), and how long it eases into
    /// and out of a climb, blocks.</summary>
    public const float MaxGrade = 0.08f;
    public const float EaseBlocks = 24f;

    /// <summary>About how long one span of a line is, blocks (a broken one takes a few rails to mend).</summary>
    public const float SpanBlocks = 16f;

    /// <summary>The farthest a line wanders off the plain curve between its stations, blocks.</summary>
    public const float MaxWander = 18f;

    /// <summary>How far a station's track ends (its ports) lie from its center along its track, blocks.</summary>
    public const int PortReach = 18;

    /// <summary>A tunnel: half its width (five cells), the air rows over the cell under its bed (the lintel the top one),
    /// and how much farther out its shell reaches (fluid there turns to stone, so nothing floods in).</summary>
    public const float TunnelHalfWidth = 2.3f;
    public const int TunnelHeight = 4;
    public const float ShellExtra = 1f;

    /// <summary>A timber frame stands every this many blocks along a line, a lantern hangs at every
    /// <see cref="LanternEveryFrames"/>th (none on a dead line).</summary>
    public const float FrameStep = 6f;
    public const int LanternEveryFrames = 4;

    /// <summary>The deepest gap a trestle's legs still reach the ground over, blocks.</summary>
    public const int MaxPropDrop = 24;

    /// <summary>Breaks: the chance a line has a collapsed stretch (a second one at the same chance again), and the
    /// chance any inner span is simply missing.</summary>
    public const float CollapseChance = 0.45f;
    public const float GapChance = 0.02f;

    /// <summary>The share of lines that are dead (no lanterns, more webs), and the web chances of a frame's corners.</summary>
    public const float DeadChance = 0.3f;
    public const float WebChance = 0.04f;
    public const float DeadWebChance = 0.3f;

    /// <summary>Carts left standing: on a station's siding, at a terminus, and on a line.</summary>
    public const float StationCartChance = 0.6f;
    public const float TerminusCartChance = 0.5f;
    public const float LineCartChance = 0.12f;

    /// <summary>The share of left carts that are chest carts.</summary>
    public const float ChestCartShare = 0.35f;

    /// <summary>The share of a terminus's wall cells near its dead end that are ore.</summary>
    public const float VeinShare = 0.45f;

    /// <summary>How many rings of cells <c>/locate railway</c> searches round the asker's.</summary>
    public const int LocateRings = 6;
}
