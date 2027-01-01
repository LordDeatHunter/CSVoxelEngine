namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the temperate hill-country features (<c>WorldGen/Uplands/</c>, Dynamic worlds only): the
/// "double hills" stacked hill tiers (<c>DoubleHills</c>) and the earth pillars with their rare cobwebbed
/// alcove chest (<c>EarthPillars</c>, <c>EarthPillarStamp</c>).
/// </summary>
public static class UplandsConfig
{
    // --- Double hills (DoubleHills): stacked hills, a broad base swell carrying smaller hills and humps ---
    // Written as a multiplier so the compiler never flags a dead branch (1 on, 0 off)
    public static readonly float DoubleHillsEnabled = WorldgenSwitches.Share("DoubleHills");
    public const int DoubleHillMaskSeedOffset = 337;
    public const int DoubleHillBackSeedOffset = 338;
    public const int DoubleHillBaseSeedOffset = 339;
    public const int DoubleHillHumpSeedOffset = 340;
    // The regions that wear stacked hills: a low-frequency mask, none below Start and full above End. Set low so
    // most temperate hill country wears them and only some regions stay plain
    public const float DoubleHillMaskFrequency = 1f / 1600f;
    public const float DoubleHillMaskStart = -0.8f;
    public const float DoubleHillMaskEnd = -0.2f;
    // Share of the weight semi-dry plains (steppe, savanna) drop, so they stay a little gentler than the forest
    public const float DoubleHillAridReduction = 0.15f;
    // Every tier's profile is a smoothstep of its noise from Start to End: 0 below Start, a flank between, and a flat
    // crest above End, so the tier's top is a bench the next tier rises from
    // Tier 1, the base: a broad swell hundreds of blocks across; below Start the valley between bases stays open
    public const float DoubleHillBaseFrequency = 1f / 600f;
    public const float DoubleHillBaseStart = -0.45f;
    public const float DoubleHillBaseEnd = 0f;
    public const float DoubleHillBaseAmplitude = 20f;      // blocks the base swell adds at full strength
    // Tier 2, the back hill: a smaller hill on the base's bench
    public const float DoubleHillBackFrequency = 1f / 260f;
    public const int DoubleHillBackOctaves = 1;
    public const float DoubleHillBackStart = -0.3f;
    public const float DoubleHillBackEnd = 0.1f;
    public const float DoubleHillBackAmplitude = 14f;      // blocks the back hill adds at full strength
    // It stands only well inside the base's crest: its height eases in as the base's noise climbs from RideStart to
    // RideEnd, both past DoubleHillBaseEnd, so a bench of plain base crest rings it
    public const float DoubleHillBackRideStart = 0.02f;
    public const float DoubleHillBackRideEnd = 0.22f;
    // Tier 3, the hump: smaller again, on the back hill's crest
    public const float DoubleHillHumpFrequency = 1f / 130f;
    public const float DoubleHillHumpStart = -0.2f;
    public const float DoubleHillHumpEnd = 0.2f;
    public const float DoubleHillHumpAmplitude = 8f;       // blocks the hump adds at full strength
    // It stands only well inside the back hill's crest (its noise past DoubleHillBackEnd)
    public const float DoubleHillHumpRideStart = 0.2f;
    public const float DoubleHillHumpRideEnd = 0.4f;

    // --- Earth pillars (EarthPillars): tall, narrow, tapering dirt spires in temperate valleys ---
    public static readonly float EarthPillarsEnabled = WorldgenSwitches.Share("EarthPillars");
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

    // --- Hill outcrops (HillOutcrops): tilted, half-buried stone ribs and low rounded stones on grassy slopes ---
    public static readonly float HillOutcropsEnabled = WorldgenSwitches.Share("HillOutcrops");
    // An outcrop field (a loose cluster): one candidate per FieldCellBlocks cell, a disc of FieldMin..MaxRadius
    public const int HillOutcropFieldCellBlocks = 80;
    public const float HillOutcropFieldChance = 0.85f;
    public const float HillOutcropFieldMinRadius = 14f;
    public const float HillOutcropFieldMaxRadius = 32f;
    // One outcrop candidate per CellBlocks cell inside a field, accepted with Chance scaled by the slope: FlatKeep
    // of it on flat ground, all of it once the ground round the site spreads SlopeFull blocks (from SlopeStart)
    public const int HillOutcropCellBlocks = 11;
    public const float HillOutcropChance = 0.75f;
    public const float HillOutcropFlatKeep = 0.04f;
    public const float HillOutcropSlopeStart = 1.5f;
    public const float HillOutcropSlopeFull = 5f;
    // The rim the slope is judged on (blocks from the center), and the widest ground spread a site accepts (no cliffs)
    public const float HillOutcropSlopeRim = 4f;
    public const int HillOutcropMaxGroundSpread = 9;
    // A rib on a slope runs up it, turned off the uphill heading by up to this many degrees
    public const float HillOutcropSlopeYawJitter = 35f;
    // No outcrop reaches this close to the origin spawn (blocks)
    public const int HillOutcropSpawnClearRadius = 96;
    // The share of sites that are a low rounded stone instead of a tilted rib
    public const float HillOutcropRoundShare = 0.2f;
    // A rib: a thin superellipsoid plate, half extents along its length, its width and its thickness (blocks), leaned
    // off upright round its length axis by up to MaxLean degrees either way and its length pitched up MinPitch..MaxPitch
    public const float HillOutcropRibMinLength = 4f;
    public const float HillOutcropRibMaxLength = 7f;
    public const float HillOutcropRibMinWidth = 1f;
    public const float HillOutcropRibMaxWidth = 1.5f;
    public const float HillOutcropRibMinThickness = 0.55f;
    public const float HillOutcropRibMaxThickness = 0.85f;
    public const float HillOutcropRibMaxLean = 25f;
    public const float HillOutcropRibMinPitch = 30f;
    public const float HillOutcropRibMaxPitch = 48f;
    // Blocks a rib and a rounded stone aim to rise over the center column's ground (the shape's size can cap it), and
    // the farthest the rock's center may sit over the ground surface, as a share of its half height (so at least about a
    // quarter of it stays buried)
    public const int HillOutcropRibMinRise = 3;
    public const int HillOutcropRibMaxRise = 6;
    public const int HillOutcropRoundMinRise = 1;
    public const int HillOutcropRoundMaxRise = 2;
    public const float HillOutcropMaxLift = 0.5f;
    // A rounded stone's half extents: horizontal Min..MaxRadius (its short side times RoundAspect), vertical
    // Min..MaxHalfHeight
    public const float HillOutcropRoundMinRadius = 1.4f;
    public const float HillOutcropRoundMaxRadius = 2.4f;
    public const float HillOutcropRoundAspect = 0.7f;
    public const float HillOutcropRoundMinHalfHeight = 0.9f;
    public const float HillOutcropRoundMaxHalfHeight = 1.3f;
    // Edge roughness: each cell's inside test moves by up to this share, so the rock's outline is ragged
    public const float HillOutcropRoughness = 0.12f;
    // Superellipse exponent of the rock's length and width (2 an ellipse, higher a squarer slab)
    public const float HillOutcropSquareness = 2.6f;
    // Cells deeper than this under their own column's ground are never written (they would only replace soil)
    public const int HillOutcropBurial = 3;
    // Material, plain stone with sparse accents: the chance a site is mossy, the share of a mossy site's top cells that
    // are mossy cobblestone, and the share of any rock cell that is cobblestone
    public const float HillOutcropMossyChance = 0.4f;
    public const float HillOutcropMossShare = 0.2f;
    public const float HillOutcropCobbleShare = 0.05f;
    // The soil cap (grass over dirt): the chance a rib and a rounded stone wear one, how high up a rib's back it reaches
    // (a hashed share up to CapShare of its rise, at least one block) and the share of those column tops it covers
    public const float HillOutcropCapChance = 0.75f;
    public const float HillOutcropRoundCapChance = 0.8f;
    public const float HillOutcropCapShare = 0.8f;
    public const float HillOutcropCapCover = 0.9f;
    // Blocks a tree trunk, a boulder or a fallen log keeps clear of an outcrop's widest reach
    public const float HillOutcropClearance = 3f;
    // The site verdict cache
    public const int HillOutcropCacheCapacity = 2048;
    public const int HillOutcropCacheGenerations = 4;

    // --- Lifted land (LiftedLand): blocks of ordinary land pushed up whole, with steep, battered rock sides ---
    public static readonly float LiftedLandEnabled = WorldgenSwitches.Share("LiftedLand");
    // One candidate per LiftedLandCellBlocks cell, kept with LiftedLandChance
    public const int LiftedLandCellBlocks = 120;
    public const float LiftedLandChance = 0.85f;
    // Nominal radius MinRadius..MaxRadius, the roll raised to RadiusSkew (more small blocks than large ones)
    public const float LiftedLandMinRadius = 9f;
    public const float LiftedLandMaxRadius = 38f;
    public const float LiftedLandRadiusSkew = 1.3f;
    // How far the lobes push the outline in and out (share of the radius) and the per-column rim jitter (blocks)
    public const float LiftedLandLobing = 0.35f;
    public const float LiftedLandRimJitter = 1.2f;
    // The block rises MinRise..MaxRise blocks over the land round it, tilted up to MaxTilt blocks rim to rim
    public const float LiftedLandMinRise = 4f;
    public const float LiftedLandMaxRise = 15f;
    public const float LiftedLandMaxTilt = 4f;
    // LiftedLandSlopeChance of the blocks instead tilt steeply as a whole: a sharp grade of
    // LiftedLandMinSlope..LiftedLandMaxSlope blocks of height per block across, in a hashed direction, one side
    // clearly higher than the other; a wide block leans at most LiftedLandMaxSlopeTilt blocks from its center
    // to its rim, so its high side does not tower over the land
    public const float LiftedLandSlopeChance = 0.5f;
    public const float LiftedLandMinSlope = 0.35f;
    public const float LiftedLandMaxSlope = 0.75f;
    public const float LiftedLandMaxSlopeTilt = 11f;
    // A block of radius at least TierMinRadius is stepped in TierChance of cases: an inner block of
    // TierMinShare..TierMaxShare of its outline rises TierMinRise..TierMaxRise more
    public const float LiftedLandTierMinRadius = 15f;
    public const float LiftedLandTierChance = 0.45f;
    public const float LiftedLandTierMinShare = 0.35f;
    public const float LiftedLandTierMaxShare = 0.65f;
    public const float LiftedLandTierMinRise = 3f;
    public const float LiftedLandTierMaxRise = 7f;
    // Blocks of open land kept between two blocks' outlines
    public const float LiftedLandGap = 8f;
    // No block within this many blocks of the origin (plus its reach), so the spawn stays open
    public const float LiftedLandSpawnClearRadius = 96f;
    // The lift fades out over the coast (ocean weight 0..OceanFade), and with the desert, wetland and range weights
    public const float LiftedLandOceanFade = 0.2f;
    // Columns within WallBand blocks inside an outline keep only WallSoil blocks of soil, so the walls show rock (and
    // the sloped face outside it is bare rock)
    public const float LiftedLandWallBand = 3.5f;
    public const int LiftedLandWallSoil = 1;
    // A wall leans out below its rim over a horizontal run of 0..WallMaxRun blocks: a smooth value noise of the rim
    // point (two octaves, WallRunPeriod and WallRunDetailPeriod blocks, the detail weighted WallRunDetail) mapped
    // through WallRunLow..WallRunHigh, so some stretches stand sheer and others spread wide; across the run the face
    // falls off as (1 - t)^WallRunCurve, steepest under the rim and easing out at its foot
    public const float LiftedLandWallMaxRun = 4f;
    public const float LiftedLandWallRunPeriod = 12f;
    public const float LiftedLandWallRunDetailPeriod = 5f;
    public const float LiftedLandWallRunDetail = 0.25f;
    public const float LiftedLandWallRunLow = 0.27f;
    public const float LiftedLandWallRunHigh = 0.73f;
    public const float LiftedLandWallRunCurve = 1.4f;
    // The site verdict cache
    public const int LiftedLandCacheCapacity = 1024;
    public const int LiftedLandCacheGenerations = 4;
}
