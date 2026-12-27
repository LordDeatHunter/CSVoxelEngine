namespace VoxelEngine.Config;

/// <summary>
/// The organic sky islands of a Dynamic world (<c>WorldGen/Sky/Islands/</c>): how they are spread through the sky's
/// volume, which forms and features they roll, and how their bodies are built. A Legacy world's islands keep their own
/// tuning in <see cref="SkyIslandConfig"/>.
/// </summary>
public static class SkyIslandBodyConfig
{
    // --- Spacing: every tier is a 3D grid of cells rolling one island each; a tier gives way to the bigger ones ---

    /// <summary>The size tiers, biggest first.</summary>
    public const int Tiers = 3;

    /// <summary>Side of a tier's cells in plan and their height, biggest tier first. A cell must stay wider than the
    /// tier's largest island plus the sky ruin box, so at most 2 x 2 cells of a row reach any box
    /// (<c>SkyIslands.MaxIslandsPerBox</c>).</summary>
    public static readonly int[] CellBlocks = [266, 162, 112];
    public static readonly int[] CellHeight = [150, 90, 58];

    /// <summary>Least and most reach of a tier's islands from their center, in blocks.</summary>
    public static readonly float[] MinReach = [46f, 24f, 11f];
    public static readonly float[] MaxReach = [96f, 48f, 22f];

    /// <summary>Skew of the size roll toward the small end of a tier.</summary>
    public const float SizeSkew = 1.2f;

    /// <summary>The chance a tier's cell rolls an island at all.</summary>
    public static readonly float[] CellChance = [0.95f, 0.95f, 0.5f];

    /// <summary>Over this height the islands grow rarer toward the sky's top, where <see cref="TopChanceShare"/> of the
    /// cells' chance is left: the highest land is the farthest from every place players stand, and costs as much to
    /// draw.</summary>
    public const int ThinFromY = 640;
    public const float TopChanceShare = 0.4f;

    /// <summary>How many places in its cell an island tries before it gives up to the bigger islands and the
    /// landmasses round it.</summary>
    public const int PlaceTries = 4;

    /// <summary>Least and most open air an island keeps round itself; two neighbors keep the mean of theirs.</summary>
    public const float MinSpace = 14f;
    public const float MaxSpace = 34f;

    /// <summary>How much closer than their space two islands count when one hangs over the other: room for the lower
    /// one's trees.</summary>
    public const float OverheadSpace = 8f;

    /// <summary>The grid spacing at which an island's discs are sampled for a landmass's land.</summary>
    public const int LandSampleBlocks = 10;

    // --- Bodies ---

    /// <summary>Spacing of the density lattice a body is interpolated from.</summary>
    public const int LatticeBlocks = 4;

    /// <summary>The most a body's noise adds to or takes from its density, as a share of its lobes' size: the broad
    /// noise that bends the outline and the finer one that roughens it.</summary>
    public const float BroadNoise = 0.42f;
    public const float FineNoise = 0.16f;

    /// <summary>Wavelength of the broad noise as a share of the island's reach, and of the fine noise in blocks.</summary>
    public const float BroadWavelengthShare = 0.95f;
    public const float FineWavelength = 21f;

    /// <summary>The knolls that lift and drop the land and its hull by up to this many blocks, on a great island, and their
    /// wavelength: they keep a smooth dome from stepping in even rings.</summary>
    public const float KnollBlocks = 3.6f;
    public const float KnollWavelength = 19f;

    /// <summary>How softly two lobes of a body run into each other.</summary>
    public const float LobeBlend = 0.16f;

    /// <summary>The share of the islands whose land lies tilted, and the least and most slope of it.</summary>
    public const float TiltChance = 0.3f;
    public const float MinTilt = 0.08f;
    public const float MaxTilt = 0.26f;

    /// <summary>The fewest cells of air between two spans of one column: a lower gap is filled.</summary>
    public const int MinSpanGap = 4;

    /// <summary>The fewest cells a span is thick, and the most spans one column of an island keeps, the
    /// highest ones.</summary>
    public const int MinSpanCells = 2;
    public const int MaxSpansPerColumn = 5;

    /// <summary>Most cells a body reaches over and under its ground level.</summary>
    public const int MaxRise = 90;
    public const int MaxDrop = 130;

    // --- Features ---

    /// <summary>The chance of a lake on an island of the two bigger tiers.</summary>
    public const float LakeChance = 0.055f;

    /// <summary>Least and most radius of a lake as a share of its island's reach, and in blocks.</summary>
    public const float LakeMinShare = 0.24f;
    public const float LakeMaxShare = 0.4f;
    public const float LakeMinRadius = 6f;
    public const float LakeMaxRadius = 24f;

    /// <summary>Least and most depth of a lake's middle.</summary>
    public const float LakeMinDepth = 3f;
    public const float LakeMaxDepth = 7f;

    /// <summary>The bank round a lake as a share of its radius, over which the shore eases into the land.</summary>
    public const float LakeBankShare = 0.45f;

    /// <summary>The most a bank may be raised to hold its lake.</summary>
    public const int LakeMaxDam = 4;

    /// <summary>How many places on its island a lake tries.</summary>
    public const int LakeTries = 24;

    /// <summary>The chance of an orchard on a meadow island of at least <see cref="OrchardMinReach"/>.</summary>
    public const float OrchardChance = 0.04f;
    public const float OrchardMinReach = 18f;

    // --- Caches ---

    /// <summary>Cached island plans (one per cell, small) and built bodies (their columns).</summary>
    public const int PlanCacheCapacity = 65536;
    public const int BodyCacheCapacity = 1024;
    public const int CacheGenerations = 4;
}
