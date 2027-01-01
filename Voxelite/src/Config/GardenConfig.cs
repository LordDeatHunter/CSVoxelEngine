namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the Lost Garden (<c>WorldGen/Garden</c>, <c>Simulation/Garden</c>): how often a great sky landmass holds one,
/// the plate and the hill it brings, the depths of its three floors and how it is found. Dynamic worlds only.
/// </summary>
public static class GardenConfig
{
    /// <summary>Master switch for the gardens.</summary>
    public static readonly bool GardensEnabled = WorldgenSwitches.IsOn("Gardens");

    // --- Placement (GardenPlacement) ---
    /// <summary>The share of great landmasses that roll a garden; about one in nine of those has no meadow to put it on,
    /// which leaves every second one.</summary>
    public const float Chance = 0.57f;
    /// <summary>How many hashed spots of its landmass a garden tries, the first good one winning.</summary>
    public const int SpotTries = 24;
    /// <summary>The farthest a spot lies from the landmass's center, as a share of the way to where the garden's plate
    /// would leave the landmass's bounding disc.</summary>
    public const float SpotSpread = 0.8f;
    /// <summary>The least distance from the landmass's coast to the garden's middle.</summary>
    public const float CoastClearBlocks = 55f;
    /// <summary>How far the garden's ground may be moved from its plate's own base to keep the whole garden in the band.</summary>
    public const int MaxBaseShift = 10;
    /// <summary>The site cache's capacity and generations (GenerationalCache).</summary>
    public const int SiteCacheCapacity = 128;
    public const int SiteCacheGenerations = 4;

    // --- The plate (GardenShape) ---
    /// <summary>The garden's own plate: its rim's least distance from the middle, and how much farther the outline noise
    /// pushes it.</summary>
    public const float RimMinBlocks = 72f;
    public const float RimWobbleBlocks = 7f;
    /// <summary>The open rift between the rim and a neighbor plate at another height.</summary>
    public const float RiftBlocks = 4f;
    /// <summary>The width of the band inside the rim across which the garden's ground eases into its own natural plate's.</summary>
    public const float BlendBlocks = 10f;
    /// <summary>A natural plate whose base lies within this many rows of the garden's is merged with it; any other keeps
    /// the rift.</summary>
    public const int MergeBaseRows = 12;
    /// <summary>The keel under the dungeon: its depth, how far out it holds it, and how much deeper its noise hangs it.</summary>
    public const float KeelDepth = 42f;
    public const float KeelFlatBlocks = 42f;
    public const float KeelNoiseRows = 5f;
    /// <summary>The keel's least depth, at the rim.</summary>
    public const float KeelMinDepth = 5f;

    // --- The hill (GardenShape) ---
    /// <summary>The cover the dungeon is laid under, whatever the seed: a dome's profile of this radius, height and exponent
    /// (1 a cone, larger a fuller dome), cut off level at <see cref="HillCoverRows"/>. The hill's own slopes hide it.</summary>
    public const float HillRadius = 48f;
    public const float HillHeight = 42f;
    public const float HillExponent = 2.6f;
    /// <summary>The rows of the hill's broad back: enough over the tallest room, and where its slopes start from.</summary>
    public const float HillCoverRows = 20f;
    /// <summary>Where the slopes leave the back, and the nearest and farthest their foot wanders from the middle.</summary>
    public const float SlopeFromBlocks = 36f;
    public const float FootMinBlocks = 57f;
    public const float FootMaxBlocks = 78f;
    /// <summary>The most rows the folds in the hill's sides add.</summary>
    public const float FoldRows = 4f;
    /// <summary>The highest row over the ground the hill can reach.</summary>
    public const int HillMaxRows = 48;
    /// <summary>From this far out the natural relief of the plate carries the hill's slopes, fully at the rim.</summary>
    public const float ReliefFromBlocks = 50f;
    /// <summary>The share of the sky tree cells on the hill that grow a tree: a forest, where a meadow has a few.</summary>
    public const float ForestTreeChance = 0.95f;
    /// <summary>The rock outcrops: how many, their radius and the rows they stand out of the grass.</summary>
    public const int Outcrops = 6;
    public const float OutcropMinRadius = 2.5f;
    public const float OutcropMaxRadius = 4.5f;
    public const float OutcropRows = 2.5f;

    // --- The dungeon (GardenLayoutBuilder) ---
    /// <summary>Locked cells round every room, and the rows of hill or island that must cover those.</summary>
    public const int ShellBlocks = 2;
    public const int CoverBlocks = 3;
    /// <summary>How far under the ground floor the second floor's and the boss floor's floors lie.</summary>
    public const int SecondFloorDrop = 14;
    public const int BossFloorDrop = 35;
    /// <summary>The boss hall's side and height inside.</summary>
    public const int BossHallSize = 38;
    public const int BossHallHeight = 17;
    /// <summary>The farthest a shell's corner, with its cover, may lie from the middle under the ground.</summary>
    public const float UndergroundReach = 50f;
    /// <summary>A doorway's height, and a gate's: three cells square.</summary>
    public const int GateRows = 3;
    /// <summary>The spacing the hanging lamps and the wall torches keep under, in blocks.</summary>
    public const int LampSpacing = 5;
    public const int TorchSpacing = 9;

    /// <summary>How many hidden nooks each upper floor tries to hold.</summary>
    public const int NooksPerFloor = 2;

    // --- The puzzles (WorldGen/Garden/Puzzles, Simulation/Garden/Puzzles) ---

    /// <summary>How far from a waterfall's pool its room is alive; everything beyond is petrified (<c>PetrifiedRoom</c>).</summary>
    public const float RestoredBlocks = 2.6f;
    /// <summary>The share of the murals that hang behind a curtain of vines.</summary>
    public const float CoveredHintShare = 0.5f;
    /// <summary>The fewest and the most of a thing a counting puzzle asks for.</summary>
    public const int LeastCount = 2;
    public const int MostCount = 9;
    /// <summary>The most of one thing a counting puzzle sets out itself.</summary>
    public const int MostSetOut = 6;
    /// <summary>Seconds a wrong flower stands open before every flower closes again.</summary>
    public const float FlowerSulkSeconds = 0.7f;
    /// <summary>Seconds a pulled stone stays down before it springs back.</summary>
    public const float PullStoneSeconds = 0.5f;
    /// <summary>Seconds a wrong button of the watching statues stays down, and until what it calls comes out of the
    /// ground.</summary>
    public const float DecoyDownSeconds = 2.4f;
    public const float DecoyTellSeconds = 0.9f;
    /// <summary>The fewest and the most thornlings a wrong button calls.</summary>
    public const int LeastDecoyThornlings = 2;
    public const int MostDecoyThornlings = 3;
    /// <summary>Seconds between two looks at a hidden wall's patch.</summary>
    public const float PatchLookSeconds = 0.25f;
    /// <summary>How many of each plant the holding statues want grow where they are reached first.</summary>
    public const int GiftCopies = 3;
    /// <summary>Seconds a wrong leaf tile holds before it gives way, and until it has grown back.</summary>
    public const float TileHoldSeconds = 0.45f;
    public const float TileRegrowSeconds = 3.5f;
    /// <summary>Seconds the trodden tiles of a leaf floor stay lit with nobody on them.</summary>
    public const float PathLapseSeconds = 1.5f;
    /// <summary>Seconds a tile of the root channels takes to turn a quarter, the water to run through one, to rise in it to
    /// its full height and to drain from one that is cut off, and to fill the basin round the root.</summary>
    public const float ChannelTurnSeconds = 0.45f;
    public const float ChannelFillSeconds = 0.34f;
    public const float ChannelRiseSeconds = 0.9f;
    public const float ChannelDrainSeconds = 1.1f;
    public const float BasinFillSeconds = 0.9f;
    /// <summary>The least seconds between two sounds of water running on through the channels.</summary>
    public const float ChannelSoundSeconds = 1.1f;
    /// <summary>How near a player must be, over the ground, for a garden's puzzles to run, and the eye for their dust,
    /// glimmers and pictures to show.</summary>
    public const int PuzzleRadiusBlocks = 96;
    public const float PuzzleEffectBlocks = 24f;
    public const float PanelDrawBlocks = 48f;

    // --- Finding it ---
    /// <summary>How many rings of landmass cells round the searcher's own a <c>/locate lost_garden</c> or a garden map
    /// scans, and how far out from the mouth its teleport lands.</summary>
    public const int LocateRings = 10;
    public const int LocateLandingGapBlocks = 6;
    /// <summary>How far over or under the garden's ground a player still discovers it.</summary>
    public const int DiscoverHeightBlocks = 96;
    /// <summary>Seconds between two scans for gardens near the players, and how near counts.</summary>
    public const float ScanSeconds = 1.5f;
    public const int TrackRadiusBlocks = 160;
}
