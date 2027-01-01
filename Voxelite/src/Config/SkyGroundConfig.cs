namespace VoxelEngine.Config;

/// <summary>
/// Tuning of what grows and lies on a Dynamic world's sky islands (<c>WorldGen/Sky/Ground</c>): the woods and plains,
/// the ponds, the rock on their steep flanks and the biome of balancing stones. A Legacy world reads none of it.
/// </summary>
public static class SkyGroundConfig
{
    // --- Soil and flanks (SkyCover) ---

    /// <summary>Skysoil cells under the turf of level ground, the most any column has.</summary>
    public const int SoilDepth = 2;

    /// <summary>From this drop to a neighboring column on, the turf lies on bare rock, so a flank shows stone under the
    /// blades hanging off its lip and not a wall of soil.</summary>
    public const int RockDrop = 3;

    /// <summary>A column that also has land rising this much beside it stands in the middle of a slope and is bare rock.</summary>
    public const int RockRise = 2;

    /// <summary>The drop a column with open sky beside it counts as.</summary>
    public const int OpenDrop = 64;

    // --- Woods and plains (SkyWoods) ---

    /// <summary>Frequency of the noise that parts woods from plains, and the values it eases between.</summary>
    public const float WoodsFrequency = 1f / 95f;
    public const float WoodsFrom = -0.12f;
    public const float WoodsTo = 0.22f;

    /// <summary>What the biggest islands add to the woods noise: the great land is wooded more often than not.</summary>
    public const float BigIslandWoods = 0.12f;

    /// <summary>Frequency of the noise that parts the sky oak's woods from the windcedar's, and the windcedar's least and
    /// most share of the trees.</summary>
    public const float CedarFrequency = 1f / 170f;
    public const float CedarMinShare = 0.1f;
    public const float CedarMaxShare = 0.75f;

    /// <summary>Root spots a tree cell tries, and how far inside the cell and from each other they must lie.</summary>
    public const int TreeTries = 6;
    public const int TreeMargin = 3;
    public const int TreeSpacing = 4;

    /// <summary>The chance one root spot takes its tree: deep in the woods, out on a plain, and on a small island.</summary>
    public const float WoodsTreeChance = 0.7f;
    public const float PlainTreeChance = 0.05f;
    public const float SmallIslandTreeChance = 0.26f;

    /// <summary>The same for the frost highland's crystal trees, which stand in thickets, and a dwarf pine among the
    /// balancing stones.</summary>
    public const float FrostThicketTreeChance = 0.2f;
    public const float FrostOpenTreeChance = 0.025f;
    public const float DwarfPineChance = 0.4f;

    // --- Undergrowth ---

    /// <summary>The share of a wood's floor that grows something: at most what the surface's forest floor does.</summary>
    public const float WoodsCover = 0.34f;

    /// <summary>The share of a plain that grows grass, from its thin patches to its thick ones, and that of its bushes
    /// and ferns.</summary>
    public const float PlainGrassMin = 0.1f;
    public const float PlainGrassMax = 0.62f;
    public const float PlainBushShare = 0.012f;
    public const float PlainFernShare = 0.03f;

    /// <summary>One frost top cell in this many holds a sapphire outcrop.</summary>
    public const int FrostCrystalRate = 170;

    /// <summary>One frost top cell in this many grows a plant.</summary>
    public const int FrostPlantRate = 7;

    // --- Ponds (SkyPonds) ---

    /// <summary>The chance an island of the two bigger tiers without a lake, an orchard or a ruin gets a pond.</summary>
    public const float IslandPondChance = 0.4f;

    /// <summary>Side of the cell of a landmass that holds at most one pond, and its chance to.</summary>
    public const int PondCellBlocks = 60;
    public const float LandPondChance = 0.6f;

    /// <summary>Least and most radius of a pond, its most depth, and the most its ground may rise and fall.</summary>
    public const float PondMinRadius = 3f;
    public const float PondMaxRadius = 7f;
    public const int PondDepth = 3;
    public const int PondMaxSlope = 3;

    /// <summary>Spots an island tries for its pond.</summary>
    public const int PondTries = 10;

    /// <summary>How far a landmass's middle, where its ruin stands, stays clear of ponds.</summary>
    public const int PondCenterClearance = 48;

    /// <summary>One water cell of a pond in this many floats a lily pad.</summary>
    public const int LilyPadRate = 9;

    /// <summary>Entries and generations of the landmass pond cache.</summary>
    public const int PondCacheCapacity = 1024;
    public const int PondCacheGenerations = 4;

    // --- Balancing stones (SkyBiomeField, SkyGravel, BalancingStones) ---

    /// <summary>Frequency of the noise whose high values are the biome of balancing stones, the value it starts at and half
    /// the width in which a landmass's ground eases into it.</summary>
    public const float StonesFrequency = 1f / 430f;
    public const float StonesMinValue = 0.66f;
    public const float StonesBlendHalfWidth = 0.03f;

    /// <summary>Side of the square cell that holds at most one stone, how far inside it the stone's middle stays (more than
    /// <see cref="StoneReach"/>, so two stones never meet) and the chance it has one.</summary>
    public const int StoneCellBlocks = 21;
    public const int StoneCellMargin = 7;
    public const float StoneChance = 0.85f;

    /// <summary>The farthest a stone reaches from its middle, sideways, and its most height: under the flora headroom.</summary>
    public const int StoneReach = 6;
    public const int StoneMaxHeight = 16;

    /// <summary>The most the ground under a stone may rise and fall.</summary>
    public const int StoneMaxSlope = 2;

    /// <summary>How far the rings raked round a stone reach past its foot.</summary>
    public const float RingBlocks = 5.5f;

    /// <summary>Frequency of the noise of neglect: over its first value the turf has taken the gravel back, over its second
    /// the rake lines have washed out.</summary>
    public const float NeglectFrequency = 1f / 26f;
    public const float TurfNeglect = 0.44f;
    public const float WashedNeglect = 0.2f;

    /// <summary>Raked gravel lies where the ground falls no more than <see cref="GravelFall"/> blocks, along both axes
    /// together, from <see cref="GravelSpan"/> blocks on one side of it to as many on the other; the neglect noise frays the
    /// line by up to <see cref="GravelFray"/>.</summary>
    public const int GravelSpan = 3;
    public const float GravelFall = 2.6f;
    public const float GravelFray = 1.6f;

    /// <summary>Entries and generations of the stone cache.</summary>
    public const int StoneCacheCapacity = 2048;
    public const int StoneCacheGenerations = 4;
}
