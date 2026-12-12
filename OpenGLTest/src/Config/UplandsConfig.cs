namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the temperate hill-country features (<c>WorldGen/Uplands/</c>, Dynamic worlds only): the
/// "double hills" second hill layer (<c>DoubleHills</c>) and the earth pillars with their rare cobwebbed
/// alcove chest (<c>EarthPillars</c>, <c>EarthPillarStamp</c>).
/// </summary>
public static class UplandsConfig
{
    // --- Double hills (DoubleHills): a smaller hill riding on the back of an existing one ---
    // Written as a multiplier so the compiler never flags a dead branch (1 on, 0 off)
    public const float DoubleHillsEnabled = 1f;
    public const int DoubleHillMaskSeedOffset = 337;
    public const int DoubleHillBackSeedOffset = 338;
    // The regions that wear double hills: a low-frequency mask, none below Start and full above End
    public const float DoubleHillMaskFrequency = 1f / 900f;
    public const float DoubleHillMaskStart = -0.15f;
    public const float DoubleHillMaskEnd = 0.25f;
    // The back hill: a smaller-scale positive field, its noise eased in from 0 to Knee
    public const float DoubleHillBackFrequency = 1f / 110f;
    public const int DoubleHillBackOctaves = 2;
    public const float DoubleHillBackKnee = 0.55f;
    public const float DoubleHillBackAmplitude = 12f;      // blocks the back hill adds at full strength
    // The back hill rises only where the main hill already stands (hill * hill mask, 0..1)
    public const float DoubleHillOnHillStart = 0.2f;
    public const float DoubleHillOnHillEnd = 0.55f;
    // Share of the main hill a double-hill region drops, so the stack stays modest
    public const float DoubleHillMainFlatten = 0.35f;

    // --- Earth pillars (EarthPillars): tall, narrow, tapering dirt spires in temperate valleys ---
    public const float EarthPillarsEnabled = 1f;
    // A pillar field: one candidate per FieldCellBlocks cell, a disc of FieldMin..MaxRadius
    public const int EarthPillarFieldCellBlocks = 192;
    public const float EarthPillarFieldChance = 0.3f;
    public const float EarthPillarFieldMinRadius = 40f;
    public const float EarthPillarFieldMaxRadius = 80f;
    // One pillar candidate per PillarCellBlocks cell inside a field, its center kept CellMargin off the cell's edges
    public const int EarthPillarCellBlocks = 24;
    public const int EarthPillarCellMargin = 4;
    public const float EarthPillarChance = 0.5f;
    // No pillar stands this close to the origin spawn (blocks)
    public const int EarthPillarSpawnClearRadius = 128;
    // A field is an open meadow: the share of tree candidates it keeps, and the blocks a trunk keeps clear of a
    // pillar's widest reach
    public const float EarthPillarFieldTreeKeep = 0.15f;
    public const float EarthPillarTreeClearance = 4f;
    // Shape: height above the ground, base radius, taper exponent (1 a straight cone, below 1 a fuller
    // spire), lean (blocks the top drifts off the base center), cross-section stretch
    public const int EarthPillarMinHeight = 12;
    public const int EarthPillarMaxHeight = 26;
    public const float EarthPillarMinRadius = 1.6f;
    public const float EarthPillarMaxRadius = 2.7f;
    public const float EarthPillarMinTaper = 0.45f;
    public const float EarthPillarMaxTaper = 0.8f;
    public const float EarthPillarMaxLean = 2.5f;
    public const float EarthPillarMaxStretch = 1.4f;
    // Per-ledge radius wobble (fraction of the radius), one roll every LedgeBlocks of height
    public const float EarthPillarLedgeWobble = 0.3f;
    public const int EarthPillarLedgeBlocks = 3;
    // Site ground: how far the rim of the footprint may spread, the lowest ground above sea level and
    // the clearance kept under the rock line (a pillar never pokes into the bare mountain band)
    public const float EarthPillarMaxGroundSpread = 4f;
    public const int EarthPillarMinGroundAboveSea = 3;
    public const int EarthPillarRockLineClearance = 2;
    // Stone strata: bands MinBand..MaxBand tall alternate dirt and stone, a stone band covering a column
    // with StoneCover chance, and the top TopDirt blocks are always dirt
    public const int EarthPillarMinBand = 3;
    public const int EarthPillarMaxBand = 6;
    public const float EarthPillarStoneCover = 0.8f;
    public const int EarthPillarTopDirt = 3;
    // The rare cobwebbed alcove at the base: the chance a wide enough pillar has one and the base radius it needs
    public const float EarthPillarAlcoveChance = 0.15f;
    public const float EarthPillarAlcoveMinRadius = 1.8f;
    // The site verdict cache
    public const int EarthPillarCacheCapacity = 2048;
    public const int EarthPillarCacheGenerations = 4;
}
