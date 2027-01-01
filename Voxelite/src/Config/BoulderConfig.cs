namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the big lone boulders (<c>WorldGen/Features/BigBoulders</c>, Dynamic worlds only): angular, faceted
/// rocks from knee-high stones to rare house-sized giants, sunk into the ground of the overworld, alone or in small
/// clusters, now and then standing in a lake's or river's shallows. The tiny 2-4 cell blobs stay in
/// <c>BoulderGenerator</c> (<see cref="WorldFeatureConfig.BouldersEnabled"/>).
/// </summary>
public static class BoulderConfig
{
    // Written as a multiplier so the compiler never flags a dead branch (1 on, 0 off)
    public static readonly float BigBouldersEnabled = WorldgenSwitches.Share("BigBoulders");

    // One candidate cluster per BigBoulderCellBlocks-square cell, kept with BigBoulderChance times its biome's share
    // (BiomeShare in BigBoulders)
    public const int BigBoulderCellBlocks = 36;
    public const float BigBoulderChance = 0.55f;

    // The main rock's half height (blocks) before the burial: most are small to mid (MinHalfHeight..MaxHalfHeight,
    // skewed small by SizeSkew); a GiantChance share is a giant (GiantMinHalfHeight..GiantMaxHalfHeight)
    public const float BigBoulderMinHalfHeight = 1.4f;
    public const float BigBoulderMaxHalfHeight = 4.2f;
    public const float BigBoulderSizeSkew = 1.6f;
    public const float BigBoulderGiantChance = 0.12f;
    public const float BigBoulderGiantMinHalfHeight = 5f;
    public const float BigBoulderGiantMaxHalfHeight = 7f;
    // Horizontal half extents as a multiple of the half height, per axis (a boulder is mostly wider than tall)
    public const float BigBoulderMinAspect = 0.85f;
    public const float BigBoulderMaxAspect = 1.3f;
    // The share of the rock's full height sunk under its center column's ground
    public const float BigBoulderMinSink = 0.25f;
    public const float BigBoulderMaxSink = 0.4f;
    // The lean of the rock's up axis (degrees). The body is a superellipsoid of this exponent (2 a sphere, higher a
    // rounded box), cut by random planes (the facets), each at MinCut..MaxCut of the body's support in its direction
    // (lower cuts deeper) and standing within FacetTilt (the up component of its normal) of vertical, one of them a
    // near-flat top at TopMinCut..TopMaxCut, plus up to MaxChips chips on the upper
    // side at ChipCut; Roughness jitters every cell's inside test so no face is perfectly smooth
    public const float BigBoulderMaxLean = 14f;
    public const float BigBoulderSquareness = 4f;
    public const int BigBoulderMinFacets = 5;
    public const int BigBoulderMaxFacets = 8;
    public const float BigBoulderFacetTilt = 0.35f;
    public const float BigBoulderMinCut = 0.58f;
    public const float BigBoulderMaxCut = 0.88f;
    public const float BigBoulderTopMinCut = 0.55f;
    public const float BigBoulderTopMaxCut = 0.82f;
    public const int BigBoulderMaxChips = 2;
    public const float BigBoulderChipCut = 0.62f;
    public const float BigBoulderRoughness = 0.06f;

    // Clusters: the chance of satellites, how many (1..MaxSatellites), their size against the main rock and how far
    // past its rim they stand (blocks)
    public const float BigBoulderClusterChance = 0.35f;
    public const int BigBoulderMaxSatellites = 3;
    public const float BigBoulderSatelliteMinScale = 0.3f;
    public const float BigBoulderSatelliteMaxScale = 0.6f;
    public const float BigBoulderSatelliteMaxGap = 3f;

    // Ground: a column under the rock is filled with stone up to the rock when the gap is at most MaxGap; a larger
    // gap (a cliff edge, a steep drop) drops the rock. Cells deeper than Burial under their column's ground are dropped
    public const int BigBoulderMaxGap = 2;
    // A big rock may be propped farther: up to this share of its half height when that is more than MaxGap
    public const float BigBoulderMaxGapPerHalfHeight = 0.5f;
    public const int BigBoulderBurial = 4;
    // A rock may stand in a lake's or river's water no deeper than this at its center column (never the ocean)
    public const int BigBoulderMaxWaterDepth = 3;
    // Tree trunks, fallen logs and the small boulders keep this far (blocks) from any column the rock covers
    public const int BigBoulderClearance = 3;
    // No boulder within this many blocks of the origin spawn
    public const int BigBoulderSpawnClearRadius = 28;

    // The rock's material: sinusoid patch fields over the rock's own frame; a cell is cobble where the patch field
    // passes CobbleThreshold, and moss where the moss field plus the up-facing bias passes MossThreshold (lower is
    // more, by biome: BigBoulders.MossBias)
    // Wave numbers in radians per block; cobble also speckles SpeckleShare of the other cells
    public const float BigBoulderPatchFrequency = 0.75f;
    public const float BigBoulderCobbleThreshold = 1.9f;
    public const float BigBoulderCobbleSpeckle = 0.03f;
    public const float BigBoulderMossThreshold = 1.3f;
    // A desert rock is red sandstone with this chance, else sandstone
    public const float BigBoulderRedSandstoneChance = 0.3f;

    public const int BigBoulderCacheCapacity = 2048;
    public const int BigBoulderCacheGenerations = 4;
}
