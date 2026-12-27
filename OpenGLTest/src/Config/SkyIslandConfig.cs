namespace VoxelEngine.Config;

/// <summary>
/// The sky layer's worldgen knobs (<c>L-12</c>): the island zones, the floating
/// islands inside them and the thick cloud sea under them. The island band itself is
/// <see cref="WorldGenerationConfig.SkyIslandBottomY"/>..<see cref="WorldGenerationConfig.SkyIslandTopY"/>, in storeys
/// (the first band up to <see cref="FirstStoreyTopY"/>, then the upper storeys over it) and the cloud sea's height and thickness are <see cref="SkyConfig.SkyCloudSeaHeight"/> and
/// <see cref="SkyConfig.SkyCloudSeaThickness"/>.
/// </summary>
public static class SkyIslandConfig
{
    /// <summary>Master switch for the sky islands (<c>SkyIslandGenerator</c>).</summary>
    public static readonly bool SkyIslandsEnabled = WorldgenSwitches.IsOn("SkyIslands");

    /// <summary>Master switch for the cloud sea (<c>CloudSeaGenerator</c>).</summary>
    public static readonly bool CloudSeaEnabled = WorldgenSwitches.IsOn("CloudSea");

    // --- Zones: one hashed candidate per zone cell, wide empty sky between them ---

    /// <summary>Side of the square cell that rolls at most one island zone.</summary>
    public const int ZoneCellBlocks = 1200;

    /// <summary>Chance a zone cell rolls a zone candidate.</summary>
    public const float ZoneChance = 1f;

    /// <summary>Skew of the zone size roll toward small (the size is u^skew), so big zones are rare.</summary>
    public const float ZoneSizeSkew = 1.6f;

    /// <summary>Radius of the smallest zone in blocks.</summary>
    public const float ZoneMinRadius = 510f;

    /// <summary>Radius of the biggest zone in blocks.</summary>
    public const float ZoneMaxRadius = 1320f;

    /// <summary>The least open sky between two zones' nominal outlines; the lower hash wins a crowd.</summary>
    public const float ZoneGapBlocks = 6f;

    /// <summary>Share of its radius a zone's outline is pulled inward by the outline noise.</summary>
    public const float ZoneWobble = 0.3f;

    /// <summary>Frequency of the zone outline noise.</summary>
    public const float ZoneWobbleFrequency = 1f / 300f;

    /// <summary>Share of the outline inside which a zone's weight is full; it eases to 0 at the rim.</summary>
    public const float ZoneCoreShare = 0.7f;

    /// <summary>The zone size (0..1) from which a zone is tier 1 (medium).</summary>
    public const float ZoneMediumSize = 0.4f;

    /// <summary>The zone size (0..1) from which a zone is tier 2 (big, the hardest mobs, <c>L-15</c>).</summary>
    public const float ZoneLargeSize = 0.75f;

    // --- Islands: one hashed candidate per island cell, accepted anywhere, denser inside zones ---

    /// <summary>Side of the square cell that rolls at most one island: small enough that a flying player's
    /// 256-block view always holds several. It must stay above 2 * (<see cref="IslandMaxRadius"/> + 1) plus the
    /// widest box <c>SkyIslands.CollectIslands</c> is asked for (the sky ruin box, 34 blocks), so at most 2 x 2
    /// island cells reach any box and <c>SkyIslands.MaxIslandsPerBox</c> holds.</summary>
    public const int IslandCellBlocks = 128;

    /// <summary>How many independent island candidates a cell rolls, one per layer: with the islands free to
    /// hang over one another, more layers fill the band's height as well as its breadth.</summary>
    public const int IslandLayers = 3;

    /// <summary>More layers of island candidates per cell that roll only round a landmass, each always a crumb,
    /// accepted where the landmass's weight beats a roll (SkyIslands): the small islands sprinkled over, under and
    /// between its plates and across its fringe.</summary>
    public const int IslandCrumbLayers = 3;

    /// <summary>The least open sky between an island's nominal outline and a landmass plate it does not hang
    /// clear over or under.</summary>
    public const float IslandPlateGapBlocks = 6f;

    /// <summary>Chance an island cell rolls a candidate (the acceptance weight thins it further).</summary>
    public const float IslandChance = 1f;

    /// <summary>The island acceptance weight anywhere in the band outside every zone, so islands are never
    /// rarer than this; a zone, or a landmass's disc and fringe, raises it toward <see cref="IslandZoneWeightShare"/>.
    /// Low, so the landmasses are most of the sky's land and the ordinary islands float between them.</summary>
    public const float IslandOpenSkyWeight = 0.15f;

    /// <summary>The share of a zone's weight an ordinary island candidate is accepted with at most.</summary>
    public const float IslandZoneWeightShare = 0.35f;

    /// <summary>Skew of the island size roll toward the small end of its range.</summary>
    public const float IslandSizeSkew = 1.2f;

    /// <summary>Radius of the smallest island: a crumb broken off a landmass (see <see cref="IslandShapeMinRadius"/>).</summary>
    public const float IslandMinRadius = 7f;

    /// <summary>Radius of the biggest island.</summary>
    public const float IslandMaxRadius = 44f;

    /// <summary>The least open sky between two islands' nominal outlines, unless one hangs clear over the other.</summary>
    public const float IslandGapBlocks = 10f;

    /// <summary>Share of its radius an island's outline is pulled inward by the outline noise.</summary>
    public const float IslandWobble = 0.35f;

    /// <summary>Frequency of the island outline noise.</summary>
    public const float IslandWobbleFrequency = 1f / 24f;

    /// <summary>How high the top domes over the island's base at its center, per block of radius.</summary>
    public const float IslandDomePerRadius = 0.15f;

    /// <summary>Most the top detail noise lifts the top.</summary>
    public const float IslandTopDetail = 1.5f;

    /// <summary>Frequency of the top detail noise.</summary>
    public const float IslandTopDetailFrequency = 1f / 10f;

    /// <summary>Least depth of the underside under the center, per block of radius.</summary>
    public const float IslandMinDepthPerRadius = 0.7f;

    /// <summary>Most depth of the underside under the center, per block of radius.</summary>
    public const float IslandMaxDepthPerRadius = 1.1f;

    /// <summary>Exponent of the underside's taper from the center (1 - t)^p: above 1 a pointed cone.</summary>
    public const float IslandTaperExponent = 1.3f;

    /// <summary>Longest stalactite hanging under the underside.</summary>
    public const float IslandStalactiteMax = 6f;

    /// <summary>The stalactite noise value above which a column hangs a stalactite.</summary>
    public const float IslandStalactiteThreshold = 0.4f;

    /// <summary>Frequency of the stalactite noise: a few blocks across.</summary>
    public const float IslandStalactiteFrequency = 1f / 4f;

    /// <summary>Cells of soil under an island's top cell.</summary>
    public const int IslandSoilDepth = 3;

    /// <summary>Room kept free over the highest island top for its plants and trees: an island's base is
    /// rolled so its top stays this far under the band's top, and a sky tree grows only inside the band.</summary>
    public const int IslandFloraHeadroom = 18;

    // --- Island shapes (SkyIslandShapes): an island of some size rolls one; the crumbs stay plain domes ---

    /// <summary>Radius from which an island rolls a shape other than the dome, and has its full outline lobes.
    /// The islands of the open sky roll their radius from here up to <see cref="IslandMaxRadius"/>; the smaller
    /// crumbs (<see cref="IslandMinRadius"/> up to here) drift only over and around a landmass, the likelier the
    /// deeper in its influence (<c>SkyLandmasses.TryFindInfluence</c>).</summary>
    public const float IslandShapeMinRadius = 14f;

    /// <summary>Share of its radius an island's outline is pulled inward by the lobes round its center, at
    /// <see cref="IslandShapeMinRadius"/> and above (less on a smaller island).</summary>
    public const float IslandLobeDepth = 0.35f;

    /// <summary>How far round the lobe noise an island's full turn runs: about this many lobes and bays.</summary>
    public const float IslandLobeTurns = 1.3f;

    /// <summary>Least and most height of a mesa's flat top over its base, per block of radius.</summary>
    public const float MesaMinRisePerRadius = 0.12f;
    public const float MesaMaxRisePerRadius = 0.4f;

    /// <summary>Least and most height of a spire's summit, per block of radius.</summary>
    public const float SpireMinRisePerRadius = 0.6f;
    public const float SpireMaxRisePerRadius = 0.95f;

    /// <summary>Height of a crater's rim and of a terraced island's top, per block of radius.</summary>
    public const float CraterRisePerRadius = 0.3f;
    public const float TerraceRisePerRadius = 0.45f;

    /// <summary>Height of a lake island's rim over its base, per block of radius.</summary>
    public const float LakeRisePerRadius = 0.3f;

    /// <summary>Share of a lake island's radius (of its wobbled outline) the lake's basin takes; the rim ring takes the rest.</summary>
    public const float LakeShoreShare = 0.72f;

    /// <summary>The smallest island a lake rolls on; a smaller island that rolls one is a dome, so every lake island is a big
    /// one.</summary>
    public const float LakeMinRadius = 26f;

    /// <summary>One top cell in this many of a lake island's rim grows a plant (flowers, tall grass, bushes): lusher than a
    /// meadow's.</summary>
    public const int LakePlantRate = 2;

    /// <summary>How many root points a sky tree cell a lake island crosses tries while each misses its land.</summary>
    public const int LakeRootTries = 6;

    /// <summary>The share of the meadow's ordinary islands of at least <see cref="OrchardMinRadius"/> that are orchards
    /// (SkyOrchards), the half-width of an orchard's square pool round its center, its depth, and how often its top grows a
    /// flower.</summary>
    public const float OrchardShare = 0.3f;
    public const float OrchardMinRadius = 14f;
    public const int OrchardPoolHalf = 2;
    public const int OrchardPoolDepth = 2;
    public const int OrchardPlantRate = 2;

    /// <summary>The chance an orchard's tree cell roots an apple tree.</summary>
    public const float OrchardTreeChance = 0.95f;

    /// <summary>Share of a lake island's rise its water level stands at: the inner half of the rim always stands over it,
    /// so the lake never spills.</summary>
    public const float LakeWaterShare = 0.5f;

    /// <summary>Share of the water level a lake's deepest floor (its middle) stands at; the floor climbs to the water level at
    /// the shore.</summary>
    public const float LakeFloorShare = 0.1f;

    /// <summary>The least chance a tree cell on a lake island roots its biome's tree, so the rim is wooded round the water.</summary>
    public const float LakeTreeChance = 0.9f;

    /// <summary>Height of one terrace of a terraced island.</summary>
    public const float IslandTerraceStep = 4f;

    /// <summary>Least and most depth of a shard's root, per block of radius.</summary>
    public const float ShardMinDepthPerRadius = 1.5f;
    public const float ShardMaxDepthPerRadius = 2.2f;

    // --- Storeys: the first band and the storeys stacked over it (SkyStoreys) ---

    /// <summary>Highest cell of the sky's first band (storey 0, from <see cref="WorldGenerationConfig.SkyIslandBottomY"/>),
    /// the whole sky before it grew storeys: its islands, landmasses, flora, trees and ruins keep exactly their old
    /// place and shape, and nothing of the storeys above is ever written at or under it.</summary>
    public const int FirstStoreyTopY = 520;

    /// <summary>Lowest cell of the first storey over the first band.</summary>
    public const int UpperStoreyBottomY = FirstStoreyTopY + 1;

    /// <summary>How many storeys stand over the first band, each with its own hash salts.</summary>
    public const int UpperStoreys = 4;

    /// <summary>The height of every upper storey's band: each island rolls its base so its whole reach stays inside it.</summary>
    public const int UpperStoreyHeight = 240;

    /// <summary>How far each upper storey's band starts over the one below: half its height, so every height but the
    /// lowest and the highest step lies in two storeys and no empty layer shows between them.</summary>
    public const int UpperStoreyStep = 120;

    /// <summary>The share of landmass cells that roll a high landmass over the first band (salt "SKYH"); its base height
    /// is skewed low (<see cref="HighLandmassHeightSkew"/>), so the big land grows rarer the higher one climbs.</summary>
    public const float HighLandmassChance = 0.45f;

    /// <summary>The exponent on the 0..1 roll of a high landmass's base over its band: over 1 keeps most low.</summary>
    public const float HighLandmassHeightSkew = 1.6f;

    /// <summary>How far a high landmass's base may lie outside an upper storey's band and still gather that storey's
    /// crumbs and denser islands round it.</summary>
    public const int HighLandmassStoreySlack = 40;

    // --- Landmasses: great floating continents, one hashed candidate per big cell (SkyLandmasses) ---

    /// <summary>Side of the square cell that rolls at most one landmass.</summary>
    public const int LandmassCellBlocks = 1000;

    /// <summary>Chance a landmass cell rolls a candidate.</summary>
    public const float LandmassChance = 1f;

    /// <summary>The same in a Dynamic world, whose organic islands fill the sky between: the great land is rarer.</summary>
    public const float DynamicLandmassChance = 0.75f;

    /// <summary>Skew of the landmass size roll toward small.</summary>
    public const float LandmassSizeSkew = 1.0f;

    /// <summary>Bounding radius of the smallest landmass.</summary>
    public const float LandmassMinRadius = 320f;

    /// <summary>Bounding radius of the biggest landmass.</summary>
    public const float LandmassMaxRadius = 640f;

    /// <summary>The least open sky between two landmasses' bounding discs.</summary>
    public const float LandmassGapBlocks = 30f;

    /// <summary>The ring around a landmass' bounding disc, as a share of its radius, in which broken-off islands drift.</summary>
    public const float LandmassFringeShare = 0.35f;

    /// <summary>The most blocks the fringe is wide, whatever the landmass' size.</summary>
    public const float LandmassFringeMaxBlocks = 150f;

    /// <summary>Share of the bounding radius that is the ellipse's long semi-axis: the rest is room for the coast's warp.</summary>
    public const float LandmassBoundShare = 1.25f;

    /// <summary>Least short-over-long ratio of a landmass's elliptical body.</summary>
    public const float LandmassMinAspect = 0.7f;

    /// <summary>How far the warp pushes a point, as a share of the long semi-axis (under <see cref="LandmassBoundShare"/> - 1).</summary>
    public const float LandmassWarp = 0.24f;

    /// <summary>Wavelength of the warp noise as a share of the long semi-axis, so a landmass bends about once across its length.</summary>
    public const float LandmassWarpWavelengthShare = 0.9f;

    /// <summary>The grid spacing at which an ordinary island's disc is sampled for the plates of a landmass under
    /// it (<c>SkyLandmasses.TryFindPlates</c>): well under the narrowest plate.</summary>
    public const int LandmassClearanceSampleBlocks = 10;

    /// <summary>Blocks the rim is roughened inward by the island outline noise.</summary>
    public const float LandmassRimWobble = 9f;

    /// <summary>Blocks in from the coast over which the top rises from the base to its hills.</summary>
    public const float LandmassTopRamp = 12f;

    /// <summary>Most blocks in from a plate's edge over which its underside thickens to its full keel (a small
    /// plate uses <see cref="PlateKeelRampShare"/> of its size instead).</summary>
    public const float LandmassKeelRamp = 60f;

    /// <summary>Least and most height of a landmass's rolling hills over its base.</summary>
    public const float LandmassMinHills = 7f;
    public const float LandmassMaxHills = 14f;

    /// <summary>Least and most depth of a landmass's keel under its base.</summary>
    public const float LandmassMinDepth = 22f;
    public const float LandmassMaxDepth = 40f;

    /// <summary>Frequency of the hill noise: a hill a hundred blocks across.</summary>
    public const float LandmassHillFrequency = 1f / 110f;

    /// <summary>Frequency of the keel noise.</summary>
    public const float LandmassKeelFrequency = 1f / 60f;

    /// <summary>Bounding radius from which a landmass counts as medium (sky mob tier 1).</summary>
    public const float LandmassMediumTierRadius = 330f;

    /// <summary>Bounding radius from which a landmass counts as big (sky mob tier 2).</summary>
    public const float LandmassBigTierRadius = 450f;

    // --- Plates: a landmass is shattered into Voronoi plates, each at its own height (SkyPlates) ---

    /// <summary>Least and most spacing of a landmass's plate sites; one size per landmass.</summary>
    public const float PlateMinBlocks = 90f;
    public const float PlateMaxBlocks = 180f;

    /// <summary>How far in its grid cell a plate's site may stand from the cell's sides, as a share of the cell:
    /// at least 0.2, so the nearest site of any point is always among the 3 x 3 cells round it.</summary>
    public const float PlateSiteMargin = 0.2f;

    /// <summary>Frequency and reach in blocks of the warp that bends the plate borders.</summary>
    public const float PlateWarpFrequency = 1f / 70f;
    public const float PlateWarpBlocks = 20f;

    /// <summary>Chance a plate is missing, leaving a hole or a bitten coast.</summary>
    public const float PlateMissingChance = 0.06f;

    /// <summary>Most blocks a plate stands above or below its landmass's base.</summary>
    public const float PlateHeightSpread = 45f;

    /// <summary>Least and most half-width of the open rift a plate keeps along its border.</summary>
    public const float PlateMinRift = 1.5f;
    public const float PlateMaxRift = 7f;

    /// <summary>Least and most a plate scales its landmass's hills.</summary>
    public const float PlateMinHillScale = 0.4f;
    public const float PlateMaxHillScale = 2f;

    /// <summary>Least and most a plate scales its landmass's keel depth.</summary>
    public const float PlateMinKeelScale = 0.6f;
    public const float PlateMaxKeelScale = 1.6f;

    /// <summary>Share of the plates that are terraced plateaus, and that carry a peak; the rest roll.</summary>
    public const float PlatePlateauShare = 0.3f;
    public const float PlatePeakShare = 0.25f;

    /// <summary>Height of one terrace of a plateau plate.</summary>
    public const float PlateTerraceStep = 5f;

    /// <summary>Share of its top height a plateau keeps right at its edge, so it ends in a cliff.</summary>
    public const float PlatePlateauEdgeShare = 0.6f;

    /// <summary>Least and most height of a peak plate's summit over its hills.</summary>
    public const float PlateMinPeak = 16f;
    public const float PlateMaxPeak = 34f;

    /// <summary>Radius of a peak's cone round the plate's site, as a share of the plate spacing.</summary>
    public const float PlatePeakRadiusShare = 0.45f;

    /// <summary>Share of the plate spacing over which a plate's underside thickens to its full keel.</summary>
    public const float PlateKeelRampShare = 0.4f;

    // --- A Dynamic world's plates (SkyPlateLand): rounded hulls under rolling, uneven tops ---

    /// <summary>The blocks in from a plate's rim over which its hull rounds down to its depth, as a share of its landmass's
    /// plate spacing.</summary>
    public const float HullRampShare = 0.42f;

    /// <summary>The share of a hull's depth that its lumps take away at the most, and their wavelength's frequency.</summary>
    public const float HullLumpShare = 0.5f;
    public const float HullLumpFrequency = 1f / 85f;

    /// <summary>The blocks in from a rim over which the land rounds up to its height.</summary>
    public const float LandShoulderBlocks = 16f;

    /// <summary>The share of a plate's relief that lies in broad hills, the rest in knolls, and the knolls' frequency.</summary>
    public const float LandHillShare = 0.66f;
    public const float LandKnollFrequency = 1f / 34f;

    /// <summary>Over this value of its own slow noise a patch of a plate's underside carries stalactites.</summary>
    public const float HullDripThreshold = 0.62f;

    // --- Sky biomes (L-13): meadow and frost highland, by a coherent 2D noise at the island's center ---

    /// <summary>Frequency of the sky biome noise: regions hundreds of blocks across, about a zone's size.</summary>
    public const float SkyBiomeFrequency = 1f / 700f;

    /// <summary>The biome noise value above which an island is frost highland; below it is meadow.</summary>
    public const float SkyFrostMinValue = 0f;

    /// <summary>
    /// Half the width, in biome noise, of the band across <see cref="SkyFrostMinValue"/> where the sky eases from meadow
    /// to frost (<see cref="VoxelEngine.WorldGen.Sky.SkyBiomeField.FrostWeight"/>): the sky grass fades from green to ice
    /// blue across it and, in Dynamic worlds, a landmass's frost flora thins out across it instead of starting at a line.
    /// </summary>
    public const float SkyFrostBlendHalfWidth = 0.2f;

    /// <summary>The longest vine hanging under an island's underside, in cells.</summary>
    public const int SkyVineMaxLength = 6;

    /// <summary>One meadow underside column in this many hangs a vine.</summary>
    public const int MeadowVineRate = 14;

    /// <summary>One frost highland underside column in this many hangs a vine.</summary>
    public const int FrostVineRate = 9;

    /// <summary>One meadow top cell in this many grows a plant (tall grass or a flower).</summary>
    public const int MeadowPlantRate = 3;

    /// <summary>One frost highland top cell in this many grows a frost fern.</summary>
    public const int FrostPlantRate = 9;

    /// <summary>One frost highland top cell in this many is a crystal outcrop instead of frosted turf.</summary>
    public const int FrostCrystalRate = 23;

    /// <summary>Side of a sky tree cell (<c>SkyTrees</c>): each cell roots at most one tree, grown inside
    /// the cell's columns, so two trees never meet. Divides the chunk size.</summary>
    public const int SkyTreeCellBlocks = 16;

    /// <summary>How far inside its cell's sides a sky tree's root stands.</summary>
    public const int SkyTreeCellMargin = 4;

    /// <summary>The rows over its root a tree of a Dynamic world's island may grow in.</summary>
    public const int SkyTreeRows = 48;

    /// <summary>The chance a meadow tree cell roots a sky oak.</summary>
    public const float MeadowTreeChance = 0.45f;

    /// <summary>The chance a frost highland tree cell roots a crystal tree.</summary>
    public const float FrostTreeChance = 0.35f;

    // --- The cloud sea under the islands ---

    /// <summary>Lowest cell of the cloud sea: <see cref="SkyConfig.SkyCloudSeaHeight"/> as a cell.</summary>
    public const int CloudSeaBottomY = (int)SkyConfig.SkyCloudSeaHeight;

    /// <summary>Highest cell of the cloud sea, <see cref="SkyConfig.SkyCloudSeaThickness"/> cells up.</summary>
    public const int CloudSeaTopY = CloudSeaBottomY + (int)SkyConfig.SkyCloudSeaThickness - 1;

    /// <summary>Frequency of the noise whose high values outline the cloud sea: broad, with a few wide holes.</summary>
    public const float CloudSeaFrequency = 1f / 240f;

    /// <summary>The cover noise value above which a column holds cloud sea; lower is denser.</summary>
    public const float CloudSeaThreshold = -0.3f;

    /// <summary>The cover noise value from which a column has the sea's full thickness.</summary>
    public const float CloudSeaCoreValue = 0.05f;

    /// <summary>Frequency of the noise that roughens the sea's top.</summary>
    public const float CloudSeaDetailFrequency = 1f / 18f;

    // --- Cloud batches: bounded puffy clouds between the islands (SkyCloudBatches, Dynamic only) ---

    /// <summary>Master switch for the cloud batches.</summary>
    public const bool CloudBatchesEnabled = true;

    /// <summary>Side of the square cell that holds at most one batch per slot; a batch stays inside its cell.</summary>
    public const int CloudBatchCellBlocks = 112;

    /// <summary>Lowest cell a batch can fill, a little over the islands' floor so the cloud sea stays its own layer.</summary>
    public const int CloudBatchBottomY = 340;

    /// <summary>Height of one slot: the sky from <see cref="CloudBatchBottomY"/> up is cut into these, each cell rolling
    /// one batch per slot, and a batch stays inside its slot.</summary>
    public const int CloudBatchSlotHeight = 130;

    /// <summary>The chance a cell's slot holds a free batch.</summary>
    public const float CloudBatchChance = 0.25f;

    /// <summary>How many places in its cell and slot a free cloud tries.</summary>
    public const int CloudBatchTries = 4;

    /// <summary>The share of the free clouds that are worms, the least and most length of one along its path and the least
    /// and most thickness of its puffs, in blocks.</summary>
    public const float CloudWormShare = 0.2f;
    public const float CloudWormMinLength = 20f;
    public const float CloudWormMaxLength = 60f;
    public const float CloudWormMinThickness = 3f;
    public const float CloudWormMaxThickness = 7f;

    /// <summary>Smallest and largest horizontal radius of a free lobed cloud (12 to 70 blocks across).</summary>
    public const float CloudBatchMinRadius = 6f;

    /// <inheritdoc cref="CloudBatchMinRadius"/>
    public const float CloudBatchMaxRadius = 35f;

    /// <summary>How strongly the radius roll leans to small batches (the roll is raised to this power).</summary>
    public const float CloudBatchSizeSkew = 2f;

    /// <summary>Cells kept clear between a batch and any island's reach, tree, structure or citadel.</summary>
    public const int CloudBatchGap = 6;

    /// <summary>How flat a lobe is: its vertical radius over its horizontal one.</summary>
    public const float CloudLobeFlatness = 0.6f;

    /// <summary>The same of a collar, a wide shallow bowl, and the share of its radius its main lobe takes: the rest is left
    /// to the smaller lobes that break up its outline.</summary>
    public const float CloudNestFlatness = 0.4f;
    public const float CloudNestMainShare = 0.74f;

    /// <summary>The chance a cell's slot first tries to wrap one of its small islands in a cloud collar.</summary>
    public const float CloudNestChance = 0.25f;

    /// <summary>Largest nominal radius of an island a collar may wrap.</summary>
    public const float CloudNestMaxIslandRadius = 18f;

    /// <summary>How far a collar reaches past its island's nominal radius, at least and at most.</summary>
    public const float CloudNestMinMargin = 5f;

    /// <inheritdoc cref="CloudNestMinMargin"/>
    public const float CloudNestMaxMargin = 12f;

    /// <summary>Cells a collar's top stays under its island's base height, so the island's top stays clear.</summary>
    public const int CloudNestTopClearance = 2;

    /// <summary>Cached batches (one per cell and slot, most of them none) and the cache's generations.</summary>
    public const int CloudBatchCacheCapacity = 2048;

    /// <inheritdoc cref="CloudBatchCacheCapacity"/>
    public const int CloudBatchCacheGenerations = 4;
}
