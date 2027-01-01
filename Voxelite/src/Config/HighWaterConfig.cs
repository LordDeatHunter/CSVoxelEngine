namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Dynamic world's inland water above the sea level: the stepped river levels (<c>WorldGen/Water/HighRivers</c>),
/// the banks and plugs that keep every raised surface sealed and the cascades at its steps (<c>WaterSeal</c>,
/// <c>ElevatedWaterSeal</c>) and the mountain tarns (<c>WaterBodies</c>). A Legacy world reads none of it.
/// </summary>
public static class HighWaterConfig
{
    // --- River levels (HighRivers) ---
    // A river's level follows a coarse reference of the land around it: a node every RiverGridBlocks holds the lowest
    // valley-free land of a 3x3 sample around it, RiverGridBlocks / 2 apart, and a column lerps its four nodes. The level
    // sits RiverLevelMargin under that reference, rounded down to a multiple of RiverStepBlocks over the sea level, so a
    // river keeps one flat level for a stretch and drops by whole steps where the land falls away; at or under one step it
    // is the sea level, which is where every river meets the sea: the reference is eased down to the sea level across the
    // folded ocean weights RiverCoastStart..RiverCoastEnd, short of the coast line, so the last steps fall inland and never
    // at the beach, however high the coast. Inside RiverSpawnClear of the origin it stays at the sea
    // level, so the spawn stays as it was.
    public const int RiverGridBlocks = 32;
    public const float RiverLevelMargin = 4f;
    public const int RiverStepBlocks = 4;
    public const int RiverSpawnClear = 96;
    public const float RiverCoastStart = 0.1f;
    public const float RiverCoastEnd = 0.32f;
    public const int RiverNodeCacheCapacity = 4096;
    public const int RiverNodeCacheGenerations = 4;

    // --- Seal (WaterSeal) ---
    // A column whose channel distance (ridge over width) is under RiverNearShare counts as beside a river for the seal,
    // so the banks just past the channel's last wet column are checked too.
    public const float RiverNearShare = 1.6f;

    // --- Tarns (WaterBodies) ---
    // A pond whose lowest rim stands at least TarnMinRim over the sea level is a mountain tarn: its rim may climb up to
    // TarnFlatness (an ordinary pond's is LakeSiteFlatness), since its surface still sits under the lowest rim point.
    public const float TarnMinRim = 36f;
    public const float TarnFlatness = 16f;
}
