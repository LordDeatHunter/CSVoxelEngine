namespace VoxelEngine.Config;

/// <summary>
/// The sea cliffs' knobs (<c>WorldGen/Coast/</c>, Dynamic worlds only): rare stretches of coast where the land rises
/// in a tall sheer cliff out of deep water, its foot undercut so the face leans out over the sea, with hashed sites
/// along it: hanging arches at the end of a headland, sea caves (grottos), open carve-ins and passages through to an
/// inland clearing. All lengths are blocks; sea level is <see cref="WorldGenerationConfig.SeaLevel"/>.
/// </summary>
public static class SeaCliffConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("SeaCliff");

    // --- Where: the regional mask (SeaCliffs.Region, seed offset 310) ---

    /// <summary>Frequency of the region noise: a cliff coast runs a few hundred blocks along the shore.</summary>
    public const float RegionFrequency = 1f / 640f;

    /// <summary>Region noise level a cliff coast starts at: high, so most coasts keep their beaches.</summary>
    public const float RegionThreshold = 0.30f;

    /// <summary>Width of the region ramp from no cliff to a full cliff. Short, so a cliff coast ends within a few
    /// dozen blocks instead of dwindling for hundreds.</summary>
    public const float RegionRamp = 0.10f;

    // --- Height: the plateau and the deep water in front (SeaCliffs.Shape) ---

    /// <summary>Lowest and highest cliff top above sea level at full strength (a noise picks between them, seed offset 311).</summary>
    public const float MinTop = 22f;
    public const float MaxTop = 42f;

    /// <summary>Frequency of the top-height noise.</summary>
    public const float TopFrequency = 1f / 260f;

    /// <summary>Ocean weight (the pre-cliff, folded one) where the plateau has climbed to its full top, going seaward
    /// from 0 (where the land is untouched). The face stands at <see cref="WorldGenerationConfig.OceanShoreWeight"/>,
    /// so the last stretch before it is a level top.</summary>
    public const float PlateauFullWeight = 0.26f;

    /// <summary>Shallowest and deepest water at the foot of the face at full strength (seed offset 312 picks): a shallow
    /// foot shows its rubble through clear water, a deep one drops straight into the blue.</summary>
    public const float MinDepth = 5f;
    public const float MaxDepth = 18f;

    /// <summary>Ocean weights over which the deep foot fades back into the ordinary sea floor, which is deeper
    /// by then: at and past the end the floor is untouched.</summary>
    public const float DeepFadeStart = 0.6f;
    public const float DeepFadeEnd = 0.8f;

    // --- The face: lean, waterline notch and roughness (SeaCliffCarver) ---

    /// <summary>Most blocks the face leans out over its foot at full strength: the cell at the waterline is this far
    /// behind the cliff's top edge (a noise, seed offset 313, scales it 0..1 along the coast).</summary>
    public const float MaxLean = 7f;

    /// <summary>Extra depth of the notch the sea cuts at the waterline, and its vertical spread (1/e half-height).</summary>
    public const float NotchDepth = 2.5f;
    public const float NotchSpread = 2.2f;

    /// <summary>Amplitude of the 3D roughness on the face (vertical grooves, seed offset 315), in blocks, and its frequencies;
    /// the site hollows' walls read the same field.</summary>
    public const float FaceRoughness = 1.8f;
    public const float FaceRoughFrequency = 1f / 9f;
    public const float FaceRoughVerticalScale = 0.35f;

    /// <summary>Frequency of the lean noise along the coast.</summary>
    public const float LeanFrequency = 1f / 120f;

    /// <summary>How far from the face (blocks, either side) a column keeps its face distance; past it the face
    /// carve and the rubble never reach.</summary>
    public const float FaceReach = 14f;

    /// <summary>Ocean-weight band around the face a column is checked for a face distance in at all.</summary>
    public const float FaceBandLow = 0.18f;
    public const float FaceBandHigh = 0.62f;

    /// <summary>Rubble at the foot: sea columns within this many blocks of the face may hold a pile of rock.</summary>
    public const float RubbleReach = 5f;

    /// <summary>Rubble pile noise threshold (higher, fewer piles) and frequency (seed offset 314).</summary>
    public const float RubbleThreshold = 0.35f;
    public const float RubbleFrequency = 1f / 5f;

    /// <summary>Rock depth below sea level the cliff rock repaint reaches down to.</summary>
    public const int RockDepth = 30;

    /// <summary>Height of one band of the cliff rock and how often a band is gray stone instead of the pale rock
    /// (one band in this many), so the cliff strata dress a few bands.</summary>
    public const int RockBandBlocks = 3;
    public const int RockStoneBandEvery = 5;

    /// <summary>The deepest any sea cliff carve reaches below sea level (the chunk's lowest hollow).</summary>
    public const int MaxCarveDepth = 20;

    // --- Sites along the face (SeaCliffSites, salt 0x5C1F) ---

    /// <summary>Site cell size: at most one site per cell, which the coastline must cross.</summary>
    public const int SiteCellBlocks = 112;

    /// <summary>A site's projected point must lie at least this far inside its cell, so sites keep apart.</summary>
    public const int SiteCellMargin = 14;

    /// <summary>Chance a cell the cliff coast crosses holds a site.</summary>
    public const float SiteChance = 0.8f;

    /// <summary>Lowest region strength a site needs at its point.</summary>
    public const float SiteMinRegion = 0.7f;

    /// <summary>Lowest guaranteed cliff top (above sea level) a site needs.</summary>
    public const float SiteMinTop = 18f;

    /// <summary>Per-site roll shares of the kinds: arch (a headland), sea cave, open carve-in; the rest pass through
    /// to an inland clearing.</summary>
    public const float ArchShare = 0.25f;
    public const float CaveShare = 0.30f;
    public const float CarveInShare = 0.25f;

    /// <summary>Least rock left over any carve's roof.</summary>
    public const float RoofMin = 7f;

    // Headland and arch
    public const float HeadlandMinLength = 30f;
    public const float HeadlandMaxLength = 42f;
    public const float HeadlandMinHalfWidth = 8f;
    public const float HeadlandMaxHalfWidth = 11f;
    /// <summary>Ocean weight change per block of the headland's signed distance (how sharply its fold bites).</summary>
    public const float HeadlandFoldSlope = 0.05f;
    /// <summary>The share of the face's lean a headland's sides keep, and how far out of the finger that eases back to the
    /// full lean.</summary>
    public const float HeadlandLeanShare = 0.25f;
    public const float HeadlandLeanReach = 6f;
    /// <summary>Half length of the arch opening along the headland, and the rock left past it at the tip.</summary>
    public const float ArchMinHalfSpan = 4f;
    public const float ArchMaxHalfSpan = 6.5f;
    public const float ArchTipRock = 7f;
    /// <summary>Arch opening height above the water as a share of the headland's height over the sea.</summary>
    public const float ArchHeightShare = 0.5f;

    // Sea cave (grotto)
    public const float CaveMinLength = 18f;
    public const float CaveMaxLength = 32f;
    public const float CaveMouthHalfWidth = 4.5f;
    public const float CaveMouthHeight = 3.5f;
    public const float CavePassageHalfWidth = 3.5f;
    public const float CaveChamberMinRadius = 7f;
    public const float CaveChamberMaxRadius = 10f;
    public const float CaveChamberHeight = 8f;
    public const float CaveWaterDepth = 5f;
    public const float CaveBend = 5f;
    /// <summary>Chance a sea cave has a skylight shaft over its chamber, and the shaft's radius.</summary>
    public const float CaveSkylightChance = 0.5f;
    public const float CaveSkylightRadius = 1.6f;
    /// <summary>The blue grotto: how far in from its mouth a grotto's floor starts to glow, and the patch field
    /// (seed offset 316) that picks which floor cells under its water are glow moss (the cells where the field passes the
    /// threshold, -1..1).</summary>
    /// <summary>How many cells along an axis from a sea hollow the cave dressing hangs no web and sets no pot, so the
    /// cave pockets an arch or a grotto opens stay bare in the daylight.</summary>
    public const int DressingClearance = 2;
    public const float GlowFromMouth = 7f;
    public const float GlowPatchFrequency = 1f / 6f;
    public const float GlowPatchThreshold = 0.15f;

    // Open carve-in
    public const float CarveInMinHalfWidth = 10f;
    public const float CarveInMaxHalfWidth = 14f;
    public const float CarveInMinDepth = 10f;
    public const float CarveInMaxDepth = 15f;
    public const float CarveInFrontHeight = 10f;
    public const float CarveInBackHeight = 3.5f;
    /// <summary>Width of the dry ledge along one side wall.</summary>
    public const float CarveInLedgeWidth = 2.6f;
    /// <summary>How far out in front the shallow rock shelf reaches, and its depth under the water.</summary>
    public const float CarveInShelfReach = 9f;
    public const int CarveInShelfDepth = 3;

    // Passage through to an inland clearing
    public const float ThroughMinLength = 12f;
    public const float ThroughMaxLength = 20f;
    public const float ThroughHalfWidth = 3.2f;
    public const float ThroughHeight = 5f;
    public const float ThroughWaterDepth = 3f;
    public const float ClearingMinRadius = 9f;
    public const float ClearingMaxRadius = 13f;
    /// <summary>Width of the clearing's steep wall band.</summary>
    public const float ClearingWall = 3f;
    /// <summary>Radius of the pool at the passage's inner end, inside the clearing.</summary>
    public const float ClearingPoolRadius = 4.5f;

    /// <summary>The site verdict cache's capacity and generations.</summary>
    public const int SiteCacheCapacity = 4096;
    public const int SiteCacheGenerations = 4;
}
