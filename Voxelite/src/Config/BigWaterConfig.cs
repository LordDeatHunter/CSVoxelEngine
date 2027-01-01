namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Dynamic world's larger water: the big river stretches (<c>WorldGen/Water/BigRivers</c>), the irregular
/// width, depth, meanders and braids of every river (<c>RiverShape</c>), its mouth (<c>RiverMouth</c>), the winding
/// lakes (<c>WindingLakes</c>), the islands of the larger ponds (<c>LakeIslands</c>) and the waterfalls that pour off a
/// cliff into a lake, a river or the sea (<c>WaterfallSites</c>, <c>WaterfallStamp</c>). A Legacy world reads none of it.
/// </summary>
public static class BigWaterConfig
{
    // --- Big rivers (BigRivers) ---
    // A slow mask over the river field picks stretches where a river swells into a big one: its channel widens by up to
    // BigRiverWidthScale and deepens to BigRiverBedDepth, and its valley widens by BigRiverValleyScale, so the larger
    // channel still sits a block or two under open floodplain banks. The mask is full only past BigRiverMaskEnd, so a
    // river widens and narrows again gradually along its course. Dry climates get BigRiverDryShare of the swelling.
    public const float BigRiverMaskFrequency = 1f / 1100f;
    public const float BigRiverMaskStart = 0.3f;
    public const float BigRiverMaskEnd = 0.6f;
    public const float BigRiverWidthScale = 3f;
    public const float BigRiverValleyScale = 1.6f;
    public const float BigRiverBedDepth = 9f;
    public const float BigRiverDryShare = 0.45f;

    // --- Irregular rivers (RiverShape) ---
    // Along its course a river narrows and widens: a noise of RiverWidthFrequency scales the channel between
    // RiverWidthMin and RiverWidthMax of its width (big-river grade included), and a pool noise of RiverPoolFrequency
    // scales the bed depth between RiverDepthMin and RiverDepthMax, so shallow runs alternate with deep pools. A second
    // meander warp (RiverMeanderFrequency, RiverMeanderAmplitude) bends the course tighter, its strength eased between
    // RiverMeanderMin and 1 by a slow mask (RiverMeanderMaskFrequency), so straight reaches alternate with tight bends.
    // Where the channel is at least BraidStartScale times the ordinary width, braid islands rise out of it wherever
    // the braid noise (BraidFrequency) passes BraidThreshold, standing up to BraidCrest over the water.
    public const float RiverWidthFrequency = 1f / 190f;
    public const float RiverWidthMin = 0.6f;
    public const float RiverWidthMax = 1.7f;
    public const float RiverPoolFrequency = 1f / 85f;
    public const float RiverDepthMin = 0.8f;
    public const float RiverDepthMax = 2.1f;
    public const float RiverMeanderFrequency = 1f / 95f;
    public const float RiverMeanderAmplitude = 24f;
    public const float RiverMeanderMaskFrequency = 1f / 900f;
    public const float RiverMeanderMin = 0.15f;
    public const float BraidStartScale = 2f;
    public const float BraidFullScale = 3.2f;
    public const float BraidFrequency = 1f / 34f;
    public const float BraidThreshold = 0.38f;
    public const float BraidFull = 0.58f;
    public const float BraidCrest = 2f;

    // --- River mouths (RiverMouth) ---
    // Across the coast belt (folded ocean weight MouthStart..MouthEnd, full just at the coast line OceanShoreWeight) a river
    // gathers for the sea: its rarity noise is raised by up to MouthMaskOpening, its carve cut MouthStrength times as
    // strongly (never past its bed) and its channel widened to MouthWidthScale times by MouthWidthEnd, where the beach goes
    // under the water. Each grows seaward, so a channel that is wet at the coast line stays wet through the beach. The carve
    // then fades out on the sea floor over MouthSeaStart..MouthSeaEnd, below the last weight a beach can stand dry at.
    // More opening or strength reaches further inland and cuts more coves into the beaches.
    public const float MouthStart = 0.2f;
    public const float MouthEnd = 0.35f;
    public const float MouthMaskOpening = 0.3f;
    public const float MouthStrength = 3f;
    public const float MouthWidthScale = 1.6f;
    public const float MouthWidthEnd = 0.42f;
    public const float MouthSeaStart = 0.5f;
    public const float MouthSeaEnd = 0.62f;

    // --- Winding lakes (WindingLakes) ---
    // One candidate per WindingLakeCellBlocks cell (WindingLakeChance), kept off the spawn (WindingLakeSpawnClear),
    // relief landmarks, volcanoes, deserts and the Charred province. A lake is a main reach WindingLakeMinHalfLength..
    // WindingLakeMaxHalfLength long either side of its center, meandering with two sine bends of rolled wavelength
    // (WindingLakeWave1*, WindingLakeWave2*) and amplitude (a share of the wavelength, WindingLakeBend1*/2*), plus up to
    // WindingLakeMaxArms side arms branching off it. Water stands at the sea level, WindingLakeMinHalfWidth..
    // WindingLakeMaxHalfWidth either side of the line, scaled along it between WindingLakeWidthMin and WindingLakeWidthMax
    // by a width noise and per column by up to WindingLakeBayAmplitude of itself (bays and headlands); its ends round off.
    // The bowl is WindingLakeMinDepth..WindingLakeMaxDepth deep in the middle. Past the water the land is cut down to a
    // flank rising WindingLakeFlankSlope + WindingLakeFlankCurve * d blocks per block, so in mountains the lake lies in a
    // steep gorge and in lowland the cut ends within a few blocks; WindingLakeFlankReach bounds it. Islets rise out of the
    // water where the islet noise passes the site's threshold, cresting up to WindingLakeIsletCrest over the water.
    public static readonly bool WindingLakesEnabled = WorldgenSwitches.IsOn("WindingLakes");
    public const int WindingLakeCellBlocks = 1536;
    public const float WindingLakeChance = 0.9f;
    public const float WindingLakeSpawnClear = 1100f;
    // A candidate is laid WindingLakeLays ways (an angle and a center shifted up to WindingLakeJitter each way); the lay
    // whose flanks stand highest wins, so a lake prefers a valley between high ground.
    public const int WindingLakeLays = 12;
    public const float WindingLakeJitter = 400f;
    public const float WindingLakeMinHalfLength = 280f;
    public const float WindingLakeMaxHalfLength = 700f;
    public const float WindingLakeWave1Min = 380f;
    public const float WindingLakeWave1Max = 760f;
    public const float WindingLakeBend1Min = 0.07f;
    public const float WindingLakeBend1Max = 0.12f;
    public const float WindingLakeWave2Min = 130f;
    public const float WindingLakeWave2Max = 240f;
    public const float WindingLakeBend2Min = 0.03f;
    public const float WindingLakeBend2Max = 0.06f;
    public const int WindingLakeMaxArms = 2;
    public const float WindingLakeArmChance = 0.65f;
    public const float WindingLakeArmMinHalfLength = 70f;
    public const float WindingLakeArmMaxHalfLength = 180f;
    public const float WindingLakeArmWidthShare = 0.6f;
    public const float WindingLakeMinHalfWidth = 26f;
    public const float WindingLakeMaxHalfWidth = 62f;
    public const float WindingLakeWidthFrequency = 1f / 170f;
    public const float WindingLakeWidthMin = 0.45f;
    public const float WindingLakeWidthMax = 1.5f;
    public const float WindingLakeBayFrequency = 1f / 70f;
    public const float WindingLakeBayAmplitude = 0.35f;
    public const float WindingLakeMinDepth = 14f;
    public const float WindingLakeMaxDepth = 30f;
    public const float WindingLakeFlankSlope = 0.6f;
    public const float WindingLakeFlankCurve = 0.011f;
    public const float WindingLakeFlankReach = 110f;
    public const float WindingLakeIsletFrequency = 1f / 48f;
    public const float WindingLakeIsletMinThreshold = 0.38f;
    public const float WindingLakeIsletMaxThreshold = 0.62f;
    public const float WindingLakeIsletCrest = 6f;
    public const float WindingLakeGuardBlocks = 24f;
    public const float WindingLakeSampleSpacing = 24f;
    public const float WindingLakeMaxDesert = 0.15f;
    public const int WindingLakeSiteCacheCapacity = 256;
    public const int WindingLakeSiteCacheGenerations = 4;

    // --- Lake islands (LakeIslands) ---
    // A pond whose size roll reaches LakeIslandMinSize grows an island with LakeIslandChance: a dome off its center by up
    // to LakeIslandOffsetShare of its radius, LakeIslandMinShare..LakeIslandMaxShare of its radius across (wobbled by the
    // lake's shape noise), cresting LakeIslandMinCrest..LakeIslandMaxCrest blocks over the water. Kept near the middle,
    // where the bowl is full depth, so open water always rings it.
    public const float LakeIslandMinSize = 0.35f;
    public const float LakeIslandChance = 0.7f;
    public const float LakeIslandOffsetShare = 0.15f;
    public const float LakeIslandMinShare = 0.18f;
    public const float LakeIslandMaxShare = 0.3f;
    public const float LakeIslandShapeAmplitude = 0.3f;
    public const int LakeIslandMinCrest = 2;
    public const int LakeIslandMaxCrest = 5;

    // --- Waterfalls (WaterfallSites, WaterfallStamp) ---
    // Up to WaterfallCandidatesPerCell candidate points per WaterfallCellBlocks cell (the cell rolled with
    // WaterfallChance); the first that stands in water with a cliff in reach is the cell's waterfall. From it the
    // site walks each cardinal direction up to WaterfallMaxReach blocks for the first dry column at least
    // WaterfallMinDrop over the water, reached within WaterfallMaxSlot dry columns of the shore (a cliff, not a hillside),
    // and at most WaterfallMaxDrop over it; from there the cut climbs on up the face for up to WaterfallClimb columns
    // while it stays steep, so a tall cliff gives a tall fall. Springs rolled WaterfallMinWidth..WaterfallMaxWidth lanes
    // wide (narrower where the cliff cannot wall that many in) open one block under the lowest cliff top around them, and a
    // slot WaterfallSlotDepth deep and WaterfallSlotPad wider than the fall on each side is cut from the cliff foot to
    // WaterfallSlotOvershoot columns into the water, so the fall pours straight down the face into an open channel. Not
    // in cold land (over WaterfallMaxCold), where the water ices, and not within WaterfallSpawnClear of the origin.
    public const int WaterfallCellBlocks = 64;
    public const int WaterfallCandidatesPerCell = 3;
    public const float WaterfallChance = 1f;
    public const int WaterfallMaxReach = 30;
    public const int WaterfallMaxSlot = 14;
    public const int WaterfallMinDrop = 8;
    public const int WaterfallClimb = 6;
    public const int WaterfallMaxDrop = 48;
    public const int WaterfallMinWidth = 2;
    public const int WaterfallMaxWidth = 3;
    public const int WaterfallSlotPad = 1;
    public const int WaterfallSlotDepth = 2;
    public const int WaterfallSlotOvershoot = 2;
    public const float WaterfallMaxCold = 0.3f;
    // Nor near the Charred line, where the rivers turn to lava (WaterBodies.IsLavaRiver at the province's
    // VolcanicClassifyThreshold): a candidate whose volcanic province reaches this value is refused, so a fall never
    // pours water into, or right beside, a lava river.
    public const float WaterfallMaxProvince = 0.4f;
    public const int WaterfallSpawnClear = 48;
    public const int WaterfallSiteCacheCapacity = 2048;
    public const int WaterfallSiteCacheGenerations = 4;
}
