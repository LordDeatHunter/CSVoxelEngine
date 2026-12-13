namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Dynamic world's inland water above the sea level: the stepped river levels (<c>WorldGen/Water/HighRivers</c>),
/// the sills and banks that keep every raised surface sealed (<c>WaterSeal</c>, <c>ElevatedWaterSeal</c>), the falls at
/// the steps (<c>RiverFalls</c>) and the mountain tarns (<c>WaterBodies</c>). A Legacy world reads none of it.
/// </summary>
public static class HighWaterConfig
{
    // --- River levels (HighRivers) ---
    // A river's level follows a coarse reference of the land around it: a node every RiverGridBlocks holds the lowest
    // valley-free land of a 3x3 sample around it, RiverGridBlocks / 2 apart, and a column lerps its four nodes. The level
    // sits RiverLevelMargin under that reference, rounded down to a multiple of RiverStepBlocks over the sea level, so a
    // river keeps one flat level for a stretch and drops by whole steps where the land falls away; at or under one step it
    // is the sea level, which is where every river meets the sea. Inside RiverSpawnClear of the origin it stays at the sea
    // level, so the spawn stays as it was.
    public const int RiverGridBlocks = 32;
    public const float RiverLevelMargin = 4f;
    public const int RiverStepBlocks = 4;
    public const int RiverSpawnClear = 96;
    public const int RiverNodeCacheCapacity = 4096;
    public const int RiverNodeCacheGenerations = 4;

    // --- Seal (WaterSeal) ---
    // A column whose channel distance (ridge over width) is under RiverNearShare counts as beside a river for the seal,
    // so the banks just past the channel's last wet column are checked too.
    public const float RiverNearShare = 1.6f;

    // --- Falls at the steps (RiverFalls) ---
    // One candidate per FallCellBlocks cell: the step column nearest a river's center line (its channel distance under
    // FallCenterShare) whose drop is at least FallMinDrop opens a fall of FallMinWidth..FallMaxWidth lanes into the pool
    // below, through the waterfalls' own slot and stamp, wherever that pool never freezes.
    public const int FallCellBlocks = 48;
    public const float FallCenterShare = 0.45f;
    public const int FallMinDrop = 3;
    public const int FallMinWidth = 1;
    public const int FallMaxWidth = 3;
    public const int FallCacheCapacity = 1024;
    public const int FallCacheGenerations = 4;

    // --- Tarns (WaterBodies) ---
    // A pond whose lowest rim stands at least TarnMinRim over the sea level is a mountain tarn: its rim may climb up to
    // TarnFlatness (an ordinary pond's is LakeSiteFlatness), since its surface still sits under the lowest rim point.
    public const float TarnMinRim = 36f;
    public const float TarnFlatness = 16f;
}
