namespace VoxelEngine.Config;

/// <summary>
/// The alpine land's knobs (<c>WorldGen/Alps</c>, Dynamic worlds only): the alpine regions, whole mountain countries of
/// long parallel ridges with a grassy ramp on one side and a sheer fluted wall on the other, deep valleys between them and a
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
    /// <summary>Spots a cell tries, and how many that hold a region it compares by the other mountains on their rim.</summary>
    public const int SpotTries = 240;
    public const int SpotsCompared = 3;
    /// <summary>Distance (blocks) between the points a spot's climate and land are judged at.</summary>
    public const float ProbeStep = 150f;
    /// <summary>Least share of a region that must lie in a climate that carries it whole; it runs out before the sea, a
    /// desert, a marsh and the snow lands on the rest. And the most its land may rise and fall.</summary>
    public const float MinHeldShare = 0.68f;
    /// <summary>How near the climate may come to the frozen waste's (which begins at 0.5) where a region begins to run out,
    /// and where it has ended.</summary>
    public const float TundraStart = 0.2f;
    public const float TundraEnd = 0.45f;
    public const float MaxLandSpread = 110f;

    // --- The region ---

    /// <summary>Half the length along the ridges and half the width across them (blocks).</summary>
    public const float MinHalfLength = 520f;
    public const float MaxHalfLength = 720f;
    public const float MinHalfWidth = 410f;
    public const float MaxHalfWidth = 510f;
    /// <summary>How far (blocks) the ridges bend together, and the bend's frequency.</summary>
    public const float BendBlocks = 62f;
    public const float BendFrequency = 1f / 430f;
    /// <summary>How far (blocks) inward the outline wobbles.</summary>
    public const float RimWobble = 64f;
    /// <summary>Blocks from the rim over which the land turns into the region's own, and the ridges reach full height.</summary>
    public const float RimFade = 90f;
    public const float RidgeRunOut = 165f;
    /// <summary>How far the valley floors lie over the land round the region, and the least height they have: over
    /// <see cref="WorldGenerationConfig.RiverLowEnd"/>, so every river dries out before the region.</summary>
    public const float ValleyLift = 5f;
    public const float LeastFloor = 38f;
    /// <summary>How much of the old land's hills and cliffs (blocks) a valley floor keeps, and how far it rolls by itself.</summary>
    public const float ValleyRelief = 1.5f;
    public const float ValleyRoll = 7f;

    // --- The ridges ---

    /// <summary>Distance between two crest lines (blocks), and how far each may lie off its place.</summary>
    public const float RidgeSpacing = 232f;
    public const float RidgeJitter = 16f;
    /// <summary>A crest's rise over the valley floors, as a share of the main horn's.</summary>
    public const float MinRidgeShare = 0.56f;
    public const float MaxRidgeShare = 0.74f;
    /// <summary>The deepest saddle of a crest line as a share taken off its rise, and the saddle beside a horn.</summary>
    public const float SaddleCut = 0.34f;
    public const float HornSaddleCut = 0.36f;
    public const float SaddleFrequency = 1f / 210f;
    /// <summary>The mean grade of the grassy ramp (blocks per block): one block a step, so it reads as a slope and can be
    /// climbed; its bow makes it steepest under the crest.</summary>
    public const float RampGrade = 0.86f;
    public const float RampBow = 1.2f;
    /// <summary>The grade of the wall on the other side, and of the talus at its foot, which reaches this share of the way
    /// up.</summary>
    public const float WallGrade = 4.6f;
    public const float TalusShare = 0.3f;
    public const float TalusGrade = 0.8f;
    /// <summary>How far (blocks) the wall's ribs stand out of its gullies, and the ribs' frequency along it.</summary>
    public const float FluteBlocks = 7f;
    public const float FluteFrequency = 1f / 17f;

    // --- The horns ---

    public const int MaxHorns = 3;
    /// <summary>The main horn's rise over the valley floors, the lesser ones' share of it, and a horn's radius at its foot
    /// as a share of its rise.</summary>
    public const float MinHornRise = 212f;
    public const float MaxHornRise = 238f;
    /// <summary>The least rise of a main horn; higher land, over which the ceiling would press it flatter, holds none.</summary>
    public const float LeastHornRise = 186f;
    public const float LesserHornShare = 0.8f;
    public const float HornRadiusShare = 0.41f;
    /// <summary>The power of the horn's flank: at 1 it is as steep at the foot as at the tip, under 1 the tip is blunt.</summary>
    public const float HornBow = 1f;
    /// <summary>Ribs round a horn (roughly), and how far they stand out of the gullies as a share of the distance to its
    /// axis.</summary>
    public const float HornRibs = 4.2f;
    public const float HornRibShare = 0.24f;
    /// <summary>How far its three broad faces stand off a round cone, and the shoulder on one side of it: its size as a share
    /// of the horn's and how far along the ridge it stands as a share of the radius.</summary>
    public const float HornFacets = 0.17f;
    public const float ShoulderShare = 0.68f;
    public const float ShoulderAside = 0.4f;
    /// <summary>Blocks kept under the ceiling (<see cref="TrailRangeConfig.CeilingHeight"/>) by a horn's smooth tip.</summary>
    public const float CeilingMargin = 6f;

    // --- Rock slabs: fins breaking out of the turf, and the teeth of a crest ---

    /// <summary>The rows of fins: how far apart (blocks down the ramp), how thick, how much they slant across the ramp,
    /// the length of one tooth and how far it stands out.</summary>
    public const float FinSpacing = 38f;
    public const float FinThickness = 7f;
    public const float FinSlant = 0.42f;
    public const float FinLength = 46f;
    public const float FinMinRise = 5f;
    public const float FinMaxRise = 15f;
    /// <summary>Chance of a tooth at the foot of a ramp and under its crest.</summary>
    public const float FinLowChance = 0.1f;
    public const float FinHighChance = 0.7f;
    /// <summary>The crest line's own teeth.</summary>
    public const float ToothLength = 27f;
    public const float ToothThickness = 7f;
    public const float ToothMinRise = 5f;
    public const float ToothMaxRise = 17f;
    public const float ToothChance = 0.74f;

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
    /// <summary>Share of the tree candidates that stand on a valley floor; none stands on a slope or over
    /// <see cref="TreeTopRise"/> blocks above the floors.</summary>
    public const float TreeKeep = 0.16f;
    public const float TreeTopRise = 26f;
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
