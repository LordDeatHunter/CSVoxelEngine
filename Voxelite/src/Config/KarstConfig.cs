namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the karst islets (<c>WorldGen/Karst/</c>, Dynamic worlds only): clusters of sheer rock islets with green
/// tops standing in the shallow and medium-deep sea off a coast and in wide lakes, after Ha Long Bay.
/// </summary>
public static class KarstConfig
{
    // Written as a multiplier so the compiler never flags a dead branch (1 on, 0 off)
    public static readonly float IsletsEnabled = WorldgenSwitches.Share("Islets");

    // --- Clusters: one candidate per ClusterCellBlocks cell, kept with ClusterChance ---
    public const int ClusterCellBlocks = 144;
    public const float ClusterChance = 0.85f;
    // Islets scatter over a disc of ClusterMinRadius..ClusterMaxRadius round the cluster's center
    public const float ClusterMinRadius = 28f;
    public const float ClusterMaxRadius = 90f;
    // How many islets a cluster places (each one is kept only where it stands wholly in its water and clear of the
    // others; a cluster rolls up to PlacementTries candidates per islet)
    public const int ClusterMinIslets = 6;
    public const int ClusterMaxIslets = 15;
    // Blocks of open water kept between two islets of one cluster
    public const float IsletGap = 3f;
    public const int PlacementTries = 4;
    // No cluster within this many blocks of the origin (plus its reach)
    public const float SpawnClearRadius = 160f;

    // --- Islet sizes ---
    // Nominal radius MinRadius..MaxRadius, the roll raised to RadiusSkew so most are small and a few are large
    public const float MinRadius = 2f;
    public const float MaxRadius = 17f;
    public const float RadiusSkew = 1.4f;
    // How far the lobes push the outline in and out (share of the radius) and the per-column jitter of the rim (blocks)
    public const float Lobing = 0.3f;
    public const float RimJitter = 1.1f;

    // --- Heights over the water ---
    // The rim of the cap stands MinRise..MaxRise over the water; a small islet rolls toward the top of the range so
    // the narrow ones are towers. A lake islet keeps LakeRiseShare of that
    public const int MinRise = 5;
    public const int MaxRise = 18;
    public const float TowerRadius = 6f;
    public const float LakeRiseShare = 0.6f;
    // The cap domes up to DomeShare of the radius at its center (at most MaxDome blocks)
    public const float DomeShare = 0.35f;
    public const float MaxDome = 7f;
    // The cap tilts up to MaxTilt blocks from one rim to the other
    public const float MaxTilt = 3f;
    // A wide islet (radius at least TierMinRadius) is stepped in TierChance of cases: an inner block of
    // TierMinShare..TierMaxShare of its outline stands TierMinRise..TierMaxRise higher
    public const float TierMinRadius = 8f;
    public const float TierChance = 0.5f;
    public const float TierMinShare = 0.4f;
    public const float TierMaxShare = 0.7f;
    public const int TierMinRise = 3;
    public const int TierMaxRise = 7;

    // --- The waterline notch: the sea has undercut the rim ---
    // NotchMinDepth..NotchMaxDepth blocks in from the rim, NotchMinHeight..NotchMaxHeight blocks over the water
    public const float NotchMinDepth = 1f;
    public const float NotchMaxDepth = 2.6f;
    public const int NotchMinHeight = 1;
    public const int NotchMaxHeight = 2;
    // A notch needs at least this much rock over it
    public const int NotchMinRoof = 3;

    // --- Where they stand ---
    // A sea islet's center and rim stand where the land height lies MinSeaDepth..MaxSeaDepth blocks under the sea level:
    // past the beach shelf, before the deep sea
    public const int MinSeaDepth = 3;
    public const int MaxSeaDepth = 40;
    // A lake islet's center and rim sit where the lake weight is at least LakeMinWeight on the same surface, so only a
    // lake wide enough to hold the islet with open water round it gets one
    public const float LakeMinWeight = 0.15f;
    // Blocks of water past the outline's farthest lobe the rim test demands
    public const float WaterMargin = 3f;
    public const float LakeWaterMargin = 2f;

    // --- Lake clusters: lakes are small next to the sea, so they roll on their own fine grid ---
    public const int LakeCellBlocks = 40;
    public const float LakeChance = 0.8f;
    public const float LakeClusterMinRadius = 4f;
    public const float LakeClusterMaxRadius = 14f;
    public const int LakeClusterMinIslets = 1;
    public const int LakeClusterMaxIslets = 3;
    public const float LakeMaxRadius = 6f;

    // --- The cap ---
    // Soil depth of an islet column: grass straight on the rock (the band is sealed), the walls bare stone
    public const int CapSoil = 2;

    // The cluster verdict cache
    public const int CacheCapacity = 1024;
    public const int CacheGenerations = 4;
}
