namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Dynamic world's larger water: the big river stretches (<c>WorldGen/Water/BigRivers</c>), the islands
/// of the larger ponds (<c>LakeIslands</c>) and the waterfalls that pour off a cliff into a lake, a river or the sea
/// (<c>WaterfallSites</c>, <c>WaterfallStamp</c>). A Legacy world reads none of it.
/// </summary>
public static class BigWaterConfig
{
    // --- Big rivers (BigRivers) ---
    // A slow mask over the river field picks stretches where a river swells into a big one: its channel widens by up to
    // BigRiverWidthScale and deepens to BigRiverBedDepth, and its valley widens by BigRiverValleyScale, so the larger
    // channel still sits a block or two under open floodplain banks. The mask is full only past BigRiverMaskEnd, so a
    // river widens and narrows again gradually along its course. Dry climates get BigRiverDryShare of the swelling.
    public const float BigRiverMaskFrequency = 1f / 1100f;
    public const float BigRiverMaskStart = 0.5f;
    public const float BigRiverMaskEnd = 0.72f;
    public const float BigRiverWidthScale = 2.6f;
    public const float BigRiverValleyScale = 1.5f;
    public const float BigRiverBedDepth = 7f;
    public const float BigRiverDryShare = 0.4f;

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
