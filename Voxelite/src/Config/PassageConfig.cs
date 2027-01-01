namespace VoxelEngine.Config;

/// <summary>
/// The mountain passages' knobs (<c>WorldGen/Passages/</c>, Dynamic worlds only): wide open ways straight through a
/// mountain, daylight at both ends, under a bridge of rock. One candidate per <see cref="CellBlocks"/> cell, laid where the
/// finished land is thinnest at floor height. Changing the cell, the scan or a shape number moves the passages of an
/// existing seed.
/// </summary>
public static class PassageConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("Passage");

    /// <summary>The candidate hash salt ("PASS").</summary>
    public const int Salt = 0x50415353;

    // --- Where ---

    /// <summary>Side of a candidate cell (blocks): at most one passage per cell, its middle anywhere inside.</summary>
    public const int CellBlocks = 512;
    /// <summary>Blocks a passage's middle keeps from its cell's edges, so two of them keep apart.</summary>
    public const int CellMargin = 48;
    /// <summary>Chance a cell looks for a passage at all.</summary>
    public const float Chance = 1f;
    /// <summary>Share of the cells that want a long way through the heart of a mountain rather than its thinnest place.</summary>
    public const float HeartShare = 0.25f;
    /// <summary>No passage's box comes this near the origin (blocks).</summary>
    public const int SpawnClearRadius = 300;

    // --- The scan: a coarse grid of the land, the lines across it that find the mountain thin, the best of them judged ---

    /// <summary>Spacing (blocks) of the grid the land is read on, and of the first look for any mountain at all.</summary>
    public const int ScanStep = 12;
    public const int LookStep = 64;
    /// <summary>How far (blocks) a line is followed from its middle to either foot.</summary>
    public const int ScanReach = 132;
    /// <summary>Least relief (blocks) in a cell worth scanning, and least rise of a crossing's middle over its feet.</summary>
    public const float MinRelief = 40f;
    public const float MinPeak = 28f;
    /// <summary>Headings tried through every point of the grid.</summary>
    public const int Headings = 20;
    /// <summary>Crossings judged on the exact land, best first, before the cell gives up.</summary>
    public const int Tries = 160;
    /// <summary>Crossings closer (blocks) than this to one that failed are not judged.</summary>
    public const float TrySpacing = 8f;
    /// <summary>How far (blocks) the grid may miss the exact land before a crossing is dropped by the grid alone.</summary>
    public const float ScanSlack = 5f;
    /// <summary>What a block of the crossing's rise is worth against a block of its length, and how much luck moves the
    /// choice (blocks).</summary>
    public const float PeakWorth = 0.9f;
    public const float Luck = 14f;
    /// <summary>The length of way under rock (blocks) a heart passage looks for.</summary>
    public const float HeartMinLength = 40f;
    public const float HeartMaxLength = 66f;

    // --- What a crossing must be ---

    /// <summary>Length under rock (blocks).</summary>
    public const float MinRoofed = 14f;
    public const float MaxRoofed = 72f;
    /// <summary>The longest way under rock as a multiple of its height: past it the daylight of the mouths is lost.</summary>
    public const float MaxLengthShare = 2.8f;
    /// <summary>The longest cutting that leads to a mouth (blocks).</summary>
    public const float MaxApproach = 72f;
    /// <summary>What makes the rock a mountain and not a lone block: how far (blocks) its crest runs on past the opening on
    /// one side at least (on both, where a rock tower carries it), and how far it is followed.</summary>
    public const float HostRun = 80f;
    public const float HostReach = 160f;
    /// <summary>What a block of the crest's run on its shorter side is worth against a block of the way's length, up to
    /// <see cref="HostRun"/> of them: a passage with mountain on both hands is the better one.</summary>
    public const float HostWorth = 0.6f;
    /// <summary>Share of the cells that take a lone block too, where they find no mountain that is better.</summary>
    public const float LoneShare = 0.12f;
    /// <summary>How far (blocks) the land outside a mouth may dip under the floor's level.</summary>
    public const float MaxDip = 4f;
    /// <summary>How far apart (blocks) the levels of the two feet may be, and the steepest floor between them.</summary>
    public const float MaxLevelGap = 12f;
    public const float MaxFloorGrade = 0.16f;
    /// <summary>The land in front of a mouth: how far (blocks) it is read, and how much it may fall or rise there.</summary>
    public const float ForecourtBlocks = 22f;
    public const float ForecourtDrop = 11f;
    public const float ForecourtRise = 8f;
    /// <summary>Blocks kept clear round the opening of water that stands over the floor, of trails and of other forms.</summary>
    public const int WaterGap = 8;
    public const int FormGap = 16;
    /// <summary>Blocks an underground site keeps from a passage's box.</summary>
    public const int UndergroundGap = 14;

    // --- The room ---

    /// <summary>Height in the middle (blocks): room-sized to huge, at most this share of the rise it goes under.</summary>
    public const float MinHeight = 11f;
    public const float MaxHeight = 32f;
    public const float MaxPeakShare = 0.62f;
    /// <summary>Half width as a share of the height, and its bounds (blocks).</summary>
    public const float MinWidthShare = 0.62f;
    public const float MaxWidthShare = 1.05f;
    public const float MinHalfWidth = 7f;
    public const float MaxHalfWidth = 23f;
    /// <summary>The rock left over the opening everywhere (blocks).</summary>
    public const int MinRoof = 7;
    /// <summary>How far (blocks) the axis bows off its straight line.</summary>
    public const float MaxBend = 9f;
    /// <summary>How much the walls swell and close along the way, and how much wider and taller a mouth opens.</summary>
    public const float WidthWander = 0.16f;
    public const float MouthFlare = 0.3f;
    public const float MouthReach = 16f;
    /// <summary>The roof's curve: 2 is a round arch, more is squarer.</summary>
    public const float ArchPower = 2.7f;
    /// <summary>Size (blocks) of the upright columns the rock breaks into, how far one stands out of a wall, and
    /// how far one hangs from the roof of the highest passage (a lower one's hang less).</summary>
    public const int ColumnBlocks = 4;
    public const float WallRelief = 3.2f;
    public const float RoofRelief = 8f;
    /// <summary>How much farther in (blocks) one column of a mouth's face may stand than another.</summary>
    public const float LipRelief = 4.5f;
    /// <summary>Broken rock banked against the walls (blocks) and how far out it reaches.</summary>
    public const float BankHeight = 3f;
    public const float BankReach = 5f;

    // --- The cuttings in front of the mouths ---

    /// <summary>Rise per block of a cutting's side, and of the way up out of its outer end.</summary>
    public const float SideGrade = 2.6f;
    public const float EndGrade = 0.6f;
    /// <summary>How far (blocks) past its foot a cutting may still trim the ground.</summary>
    public const float EndRun = 14f;

    // --- The rock round it ---

    /// <summary>Blocks of wall kept whole beside the opening and of rock under its floor: no cave opens there.</summary>
    public const int SealBlocks = 7;
    public const int SealDepth = 5;

    // --- Cover ---

    /// <summary>How far in (blocks) from the open sky the floor is all turf, and where the last patches of it end.</summary>
    public const float TurfFull = 14f;
    public const float TurfEnd = 44f;
    /// <summary>Share of the turf's cells that carry a plant.</summary>
    public const float PlantShare = 0.3f;
    /// <summary>How far in (blocks) glowing mushrooms begin, and the share of the ground's cells that carry one.</summary>
    public const float GlowInside = 15f;
    public const float GlowShare = 0.03f;

    // --- Cache ---
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;
}
