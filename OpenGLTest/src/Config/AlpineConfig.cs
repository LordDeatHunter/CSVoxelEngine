namespace VoxelEngine.Config;

/// <summary>
/// The alpine land's knobs (<c>WorldGen/Alps</c>, Dynamic worlds only): the alpine regions, whole mountain countries of
/// broad parallel ridges with a long grass slope on one side and bands of cliff on the other, wide valleys between them and a
/// horn or two over the rest, and the high meadows on some of the great ranges
/// (<see cref="TrailRangeConfig"/>). Changing a cell size, a salt or a shape number re-lays every region of an existing seed.
/// </summary>
public static class AlpineConfig
{
    /// <summary>Master switches, multipliers so the compiler never flags the dead branch: the regions, and the meadows on the
    /// great ranges.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("Alpine");
    public static readonly float MeadowsEnabled = WorldgenSwitches.Share("AlpineMeadow");

    // --- Seed offsets and salts (audited unused) ---
    public const int WarpSeedOffset = 851;
    public const int FormSeedOffset = 852;
    public const int FluteSeedOffset = 853;
    public const int PatchSeedOffset = 854;
    /// <summary>The candidate hash salt ("ALPS").</summary>
    public const int Salt = 0x414C5053;

    // --- Where ---

    /// <summary>Side of a candidate cell (blocks). A region lies wholly inside its cell.</summary>
    public const int CellBlocks = 5000;
    public const float Chance = 0.95f;
    /// <summary>Spots a cell tries, and how many that hold a region it compares by their whole ridges and
    /// the other mountains on their rim.</summary>
    public const int SpotTries = 240;
    public const int SpotsCompared = 5;
    /// <summary>Distance (blocks) between the points a spot's climate and land are judged at.</summary>
    public const float ProbeStep = 150f;
    /// <summary>Least share of a region that must lie in a climate that carries it whole; it runs out before the sea, a
    /// desert, a marsh and the snow lands on the rest. And the most its land may rise and fall.</summary>
    public const float MinHeldShare = 0.5f;
    /// <summary>How near the climate may come to the frozen waste's (which begins at 0.5) where a region begins to run out,
    /// and where it has ended.</summary>
    public const float TundraStart = 0.2f;
    public const float TundraEnd = 0.45f;
    public const float MaxLandSpread = 145f;

    // --- The region ---

    /// <summary>Half the length along the ridges and half the width across them (blocks).</summary>
    public const float MinHalfLength = 700f;
    public const float MaxHalfLength = 900f;
    public const float MinHalfWidth = 800f;
    public const float MaxHalfWidth = 870f;
    /// <summary>How far (blocks) the ridges bend together, and the bend's frequency.</summary>
    public const float BendBlocks = 62f;
    public const float BendFrequency = 1f / 430f;
    /// <summary>How far (blocks) inward the outline wobbles.</summary>
    public const float RimWobble = 40f;
    /// <summary>Blocks from the rim over which the land turns into the region's own, and the ridges reach full height.</summary>
    public const float RimFade = 120f;
    public const float RidgeRunOut = 200f;
    /// <summary>How far the valley floors lie over the land round the region, and the least height they have: over
    /// <see cref="WorldGenerationConfig.RiverLowEnd"/>, so every river dries out before the region.</summary>
    public const float ValleyLift = 5f;
    public const float LeastFloor = 38f;
    /// <summary>How much of the old land's hills and cliffs (blocks) a valley floor keeps, and how far it rolls by itself.</summary>
    public const float ValleyRelief = 1.5f;
    public const float ValleyRoll = 7f;

    // --- The ridges ---

    /// <summary>Distance between two crest lines (blocks), and how far each may lie off its place. The flanks take about two
    /// and three quarter times a crest's rise of it, the valley floor the rest.</summary>
    public const float RidgeSpacing = 505f;
    public const float RidgeJitter = 20f;
    /// <summary>A crest's rise over the valley floors, as a share of the main horn's.</summary>
    public const float MinRidgeShare = 0.56f;
    public const float MaxRidgeShare = 0.7f;
    /// <summary>The deepest saddle of a crest line as a share taken off its rise, and the saddle beside a horn.</summary>
    public const float SaddleCut = 0.3f;
    public const float HornSaddleCut = 0.26f;
    public const float SaddleFrequency = 1f / 260f;
    /// <summary>The share of the rise the rock begins at on a ridge's steep side; its other side is grass to the
    /// crest.</summary>
    public const float RidgeRockShare = 0.5f;
    /// <summary>How far spurs and combes push a flank out and in, as a share of its width, and the blocks from one to the
    /// next (roughly).</summary>
    public const float SpurShare = 0.2f;
    public const float SpurLength = 95f;
    /// <summary>Distance (blocks) between the points along a ridge its height is held at
    /// (<c>AlpineRidge.Kept</c>).</summary>
    public const float KeptStep = 60f;
    /// <summary>How far (blocks) the foothills roll by themselves.</summary>
    public const float FootRoll = 9f;
    /// <summary>Two bodies melt together where they stand within this many blocks of one height.</summary>
    public const float JoinBlocks = 26f;

    // --- The rock: bands of cliff with ledges between them ---

    /// <summary>Blocks of height from one band to the next, the share of the way in that is ledge, and the share of the
    /// height the ledge itself climbs.</summary>
    public const float BandSpacing = 30f;
    public const float LedgeShare = 0.7f;
    public const float LedgeRise = 0.3f;
    /// <summary>How far up (share of the mountain's rise) the ledges are green.</summary>
    public const float LedgeTurfShare = 0.72f;
    /// <summary>How far (blocks) the ribs stand over their gullies, to either side of the even rock, and their frequency
    /// along a ridge.</summary>
    public const float FluteRise = 5f;
    public const float FluteFrequency = 1f / 17f;
    /// <summary>How far down from the rock (share of the rise) its rubble fans reach.</summary>
    public const float FanShare = 0.2f;

    // --- The horns ---

    public const int MaxHorns = 3;
    /// <summary>The main horn's rise over the valley floors.</summary>
    public const float MinHornRise = 212f;
    public const float MaxHornRise = 238f;
    /// <summary>The least rise of a main horn; higher land, over which the ceiling would press it flatter, holds none.</summary>
    public const float LeastHornRise = 186f;
    /// <summary>The lesser horns' share of the main one's rise.</summary>
    public const float LesserHornShare = 0.8f;
    /// <summary>How much longer a horn is along its ridge than across.</summary>
    public const float HornStretch = 1.25f;
    /// <summary>The share of the rise a horn's rock begins at on the grass side and on the steep one.</summary>
    public const float HornRampRockShare = 0.62f;
    public const float HornSteepRockShare = 0.43f;
    /// <summary>Ribs round a horn (roughly two for each).</summary>
    public const float HornRibs = 3.4f;
    /// <summary>How far its three broad faces stand off a round cone, and the shoulder on one side of it: its size and how
    /// far along the ridge it stands, as shares of the horn's rise.</summary>
    public const float HornFacets = 0.1f;
    public const float ShoulderShare = 0.74f;
    public const float ShoulderAside = 0.62f;
    /// <summary>Blocks kept under the ceiling (<see cref="TrailRangeConfig.CeilingHeight"/>) by a horn's smooth tip.</summary>
    public const float CeilingMargin = 6f;

    // --- Rock slabs: fins breaking out of the turf, and the teeth of a crest ---

    /// <summary>The rows of fins: how far apart (blocks down the ramp), how thick, how much they slant across the ramp,
    /// the length of one tooth and how far it stands out.</summary>
    public const float FinSpacing = 38f;
    public const float FinThickness = 7f;
    public const float FinSlant = 0.42f;
    public const float FinLength = 46f;
    public const float FinMinRise = 4f;
    public const float FinMaxRise = 10f;
    /// <summary>Chance of a tooth at the foot of a ramp and under its crest.</summary>
    public const float FinLowChance = 0.1f;
    public const float FinHighChance = 0.7f;
    /// <summary>The crest line's own teeth.</summary>
    public const float ToothLength = 27f;
    public const float ToothThickness = 7f;
    public const float ToothMinRise = 2f;
    public const float ToothMaxRise = 7f;
    public const float ToothChance = 0.6f;

    // --- The high turf ---

    /// <summary>Soil (blocks) under the turf.</summary>
    public const int TurfSoil = 1;
    /// <summary>How far (blocks) the turf hangs down a step, and how deep under the lowest ground beside it a face's rock is
    /// sound (<c>AlpineSkin</c>).</summary>
    public const int TurfHang = 3;
    public const int SkinDepth = 4;
    /// <summary>Distance between two thin beds in a face (blocks) and a bed's share of it; and how far a rib must stand out
    /// (-1..0) to be pale.</summary>
    public const float BedSpacing = 47f;
    public const float BedShare = 0.045f;
    public const float PaleRib = -0.3f;
    /// <summary>How far toward the lush meadow tint an alpine region's and a meadow range's grass leans, and that
    /// tint's climate.</summary>
    public const float TintShare = 0.85f;
    public const float TintWarmth = 0.8f;
    public const float TintWetness = 0.8f;
    /// <summary>Share of the tree candidates that stand on a valley floor and in the woods of the lower slopes, which thin
    /// out toward <see cref="TreeTopRise"/> blocks above the floors.</summary>
    public const float TreeKeep = 0.14f;
    public const float WoodKeep = 0.75f;
    public const float TreeTopRise = 72f;
    /// <summary>Share of the turf that grows a grass tuft, and of a flower patch that flowers.</summary>
    public const float TuftShare = 0.13f;
    public const float FlowerShare = 0.16f;

    // --- Snow: patches in gullies and hollows only ---

    /// <summary>Rise over the valley floors from which a shaded gully or the hollow under a wall holds snow.</summary>
    public const float SnowRise = 58f;

    // --- The meadows on the great ranges ---

    /// <summary>Chance a great range in a climate where grass grows carries high meadows.</summary>
    public const float MeadowChance = 0.75f;
    /// <summary>How many of the points along its crest (<c>CraggyRangeSite.Knots</c>) must lie in such a climate.</summary>
    public const int MeadowKnots = 4;
    /// <summary>How far the meadow side's walls melt into one even ramp.</summary>
    public const float MeadowEven = 0.9f;

    /// <summary>Steepest smooth face a meadow lies on, and how much higher the snow begins on its side.</summary>
    public const float MeadowMaxSlope = 2.1f;
    public const float MeadowSnowLift = 118f;

    // --- Cache ---
    public const int CacheCapacity = 256;
    public const int CacheGenerations = 4;
}
