namespace VoxelEngine.Config;

/// <summary>
/// Worldgen feature tuning: pebbles, flowers, foliage, cotton and the scenery generators (fallen
/// logs, boulders, reeds, lily pads, glow mushrooms, cave formations, gravel and sand pockets,
/// cairns, underground pools, ruined pillars, desert wells, geodes, meteors, hot springs, sea
/// stacks and oases).
/// </summary>
public static class WorldFeatureConfig
{
    // --- Pebbles (PebbleGenerator) ---
    // Ankle-high stones in rare low-frequency patches; a density roll thins inside them
    public static readonly bool PebblesEnabled = WorldgenSwitches.IsOn("Pebbles");
    public const float PebblePatchFrequency = 1f / 96f;
    public const float PebblePatchThreshold = 0.25f;
    public const float PebbleDensity = 0.08f;
    // Edge length of one stone, in whole texels (footprint and height alike)
    public const int PebbleMinSizeTexels = 4;
    public const int PebbleMaxSizeTexels = 8;
    // Fraction of natural pebble stones that are obsidian instead of flint (~1% per rock), and in the
    // volcanic province's Charred land (PebbleGenerator.IsObsidianAt), where obsidian is common
    public const float PebbleObsidianChance = 0.01f;
    public const float PebbleObsidianCharredChance = 0.35f;
    // The stone scatter (piles of the surface's own stone where no flint lies): broader, denser patches than the
    // flint's, so stone pebbles are the common sight and flint the find
    public const float StonePebblePatchFrequency = 1f / 64f;
    public const float StonePebblePatchThreshold = -0.1f;
    public const float StonePebbleDensity = 0.1f;

    // --- Ground sticks (StickGenerator) ---
    // Lone branches lying where wood falls: one roll per column, admitted under the near-tree share when a leafy tree
    // roots within StickTreeReach columns, and under the far smaller open share anywhere in a wooded biome
    public static readonly bool SticksEnabled = WorldgenSwitches.IsOn("Sticks");
    public const int StickTreeReach = 3;
    public const float StickNearTreeDensity = 0.018f;
    public const float StickOpenDensity = 0.003f;
    public const float StickSavannaOpenDensity = 0.001f;
    // The share of natural piles that hold two sticks instead of one (never more)
    public const float StickPairChance = 0.12f;

    // --- Flowers (FlowerGenerator over PlantClumps) ---
    // Meadow cross-blocks in clumps on dry grass, only where the forest is open enough
    public static readonly bool FlowersEnabled = WorldgenSwitches.IsOn("Flowers");
    public const int MeadowCellShift = 5;
    public const int MeadowRadius = 8;
    public const int MeadowJitter = 3;
    public const int MeadowMinMembers = 4;
    public const float MeadowClumpChance = 0.45f;
    public const float MeadowEdgeDensity = 0.4f;
    // ForestOpenness a clump's center needs: the open stretches between the woodland
    public const float MeadowMinOpenness = 0.55f;
    // Inside a meadow, at most one flower per MeadowFlowerSpacing x MeadowFlowerSpacing patch, rolled
    // with MeadowFlowerChance: the flowers spread over the meadow instead of bunching up
    public const int MeadowFlowerSpacing = 3;
    public const float MeadowFlowerChance = 0.7f;

    // --- Dynamic desert flora (DesertFloraGenerator) ---
    // Sparse clumps outside the hard sand core; rolls thin continuously through the erg fringe.
    public static readonly bool DesertFloraEnabled = WorldgenSwitches.IsOn("DesertFlora");
    public const int DesertFloraCellShift = 5;
    public const int DesertFloraRadius = 6;
    public const int DesertFloraJitter = 4;
    public const int DesertFloraMinMembers = 4;
    public const float DesertFloraClumpChance = 0.65f;
    public const float DesertFloraEdgeDensity = 0.35f;
    public const float SmallCactusChance = 0.25f;
    public const float DesertFlowerChance = 0.45f;
    public const float CactusFlowerChance = 0.35f;
    // Bones on the open sand, outside the flora clumps: a column's chance of bones, and the share of those that are a
    // skull rather than a scatter of bones (both mined for one to three bones)
    public const float DesertBonesChance = 0.0025f;
    public const float DesertSkullShare = 0.35f;

    // --- Foliage (FoliageGenerator) ---
    // Ground cover on the biome's own surface: forest grass tufts are common, desert dead shrubs
    // sparse. Each is gated by a low-frequency patch and then a position-hash density roll.
    public static readonly bool FoliageEnabled = WorldgenSwitches.IsOn("Foliage");
    public const float GrassPatchFrequency = 1f / 48f;
    public const float GrassPatchThreshold = 0.05f;
    // The jungle's mud patches (JungleMud, seed offset 188): wet ground where the noise tops the threshold
    public const float JungleMudFrequency = 1f / 36f;
    public const float JungleMudThreshold = 0.2f;
    // The tuft density runs from the dry end to the wet end of the climate's wetness
    public const float GrassDensityDry = 0.15f;
    public const float GrassDensityWet = 0.5f;
    // Dynamic ground cover is denser in wet regions; the Legacy endpoints stay unchanged.
    public const float DynamicGrassDensityDry = 0.22f;
    public const float DynamicGrassDensityWet = 0.68f;
    // The Dynamic jungle floor skips the patch gate: this share of its columns grows cover
    public const float DynamicJungleCoverDensity = 0.8f;
    // JungleBushGenerator: the chance a jungle (or forest) eight-block cell's site grows a bush
    public const float JungleBushChance = 0.65f;
    public const float ForestBushChance = 0.06f;
    public const float ShrubPatchFrequency = 1f / 64f;
    public const float ShrubPatchThreshold = 0.2f;
    public const float ShrubDensity = 0.04f;

    // --- Cotton (CottonGenerator over PlantClumps) ---
    // Clumped, not scattered: at most one clump per 2^CottonCellShift-block cell, accepted with
    // CottonClumpChance and only on the savanna before the desert line: a savanna center whose
    // desert weight (0.5 on the desert line itself) stays under CottonMaxDesertWeight, where the
    // savanna/sand border dither starts, so a clump never lands on dithered sand. The center sits up to CottonJitter
    // blocks off the cell's middle, so centers are at least 2^shift - 2 * jitter apart, and the clump
    // fills a CottonRadius disc: the CottonMinMembers cells nearest the center always, the rest with
    // a density falling from 1 at the center to CottonEdgeDensity at the rim. Clumps never overlap
    // while that spacing exceeds 2 * radius.
    public static readonly bool CottonEnabled = WorldgenSwitches.IsOn("Cotton");
    public const int CottonCellShift = 6;
    public const int CottonJitter = 16;
    public const int CottonRadius = 3;
    public const int CottonMinMembers = 5;
    public const float CottonClumpChance = 0.6f;
    public const float CottonEdgeDensity = 0.1f;
    public const float CottonMaxDesertWeight = 0.5f - WorldGenerationConfig.BiomeBorderDither;

    // --- Wild crops (WildCropGenerator over PlantClumps): wild wheat on the steppe, wild barley in the forest ---
    // The cotton's clump shape, each crop with its own salt: at most one clump per 2^WildCropCellShift-block cell,
    // accepted with WildCropClumpChance where the center stands in the crop's biome. Dynamic worlds only.
    public const int WildCropCellShift = 6;
    public const int WildCropJitter = 16;
    public const int WildCropRadius = 3;
    public const int WildCropMinMembers = 4;
    public const float WildCropClumpChance = 0.35f;
    public const float WildCropEdgeDensity = 0.15f;

    // --- Fallen logs (FallenLogGenerator): a rare hollow log of the biome's tree species on the floor ---
    public static readonly bool FallenLogsEnabled = WorldgenSwitches.IsOn("FallenLogs");
    // One candidate log per 2^FallenLogCellShift-block cell, accepted with FallenLogChance
    public const int FallenLogCellShift = 5;
    public const float FallenLogChance = 0.3f;
    public const int FallenLogMinLength = 3;
    public const int FallenLogMaxLength = 5;

    // --- Boulders (BoulderGenerator): a rare blob of stone or cobblestone on the forest, taiga,
    // steppe and savanna floor ---
    public static readonly bool BouldersEnabled = WorldgenSwitches.IsOn("Boulders");
    // One candidate boulder per 2^BoulderCellShift-block cell, accepted with BoulderChance
    public const int BoulderCellShift = 5;
    public const float BoulderChance = 0.2f;
    public const int BoulderMinBlocks = 2;
    public const int BoulderMaxBlocks = 4;

    // --- Reeds (ReedGenerator): clumps of reeds on the columns at a water's edge ---
    public static readonly bool ReedsEnabled = WorldgenSwitches.IsOn("Reeds");
    public const int ReedCellShift = 5;
    public const float ReedClumpChance = 0.6f;
    public const int ReedRadius = 2;
    public const int ReedJitter = 2;
    public const int ReedMinMembers = 2;
    public const float ReedEdgeDensity = 0.35f;
    // The edge band: ground this far under the water level (or level with it) takes reeds
    public const int ReedShallowDepth = 1;

    // --- Lily pads (LilyPadGenerator): a pad on a still lake's surface ---
    public static readonly bool LilyPadsEnabled = WorldgenSwitches.IsOn("LilyPads");
    public const float LilyPadChance = 0.35f;

    /// <summary>Share of existing pad sites that carry a water lily.</summary>
    public const float LilyBloomShare = 0.28f;

    // --- Glow mushrooms (GlowMushroomGenerator): a dim cyan light on deep cave floors ---
    public static readonly bool GlowMushroomsEnabled = WorldgenSwitches.IsOn("GlowMushrooms");
    public const float GlowMushroomChance = 0.04f;
    // Blocks under the column's height a mushroom needs (deep caves, never the surface)
    public const int GlowMushroomMinDepth = 12;

    // --- Cave formations (CaveFormationGenerator): stalactites on ceilings, stalagmites on
    // floors, and a stalagmite under every stalactite's drip point ---
    public static readonly bool CaveFormationsEnabled = WorldgenSwitches.IsOn("CaveFormations");
    public const float StalactiteChance = 0.03f;
    public const float StalagmiteChance = 0.03f;
    public const int CaveFormationMinDepth = 8;

    // --- Gravel and sand pockets (GravelPocketGenerator): loose blobs buried inside stone that
    // cave in when mined ---
    public static readonly bool GravelPocketsEnabled = WorldgenSwitches.IsOn("GravelPockets");
    public const float GravelPocketFrequency = 1f / 24f;
    // Threshold on the OreNoiseLattice-interpolated field, a touch under the per-cell 0.3 so the
    // smoother field keeps about the same loose share of deep stone
    public const float GravelPocketThreshold = 0.29f;
    // Blocks under the column's surface a pocket needs (soil and rock caps stay solid)
    public const int GravelPocketMinBurial = 3;
    // Share of a pocket's cells that are sand rather than gravel (Legacy, which mixes them cell by cell)
    public const float GravelPocketSandShare = 0.35f;
    // Dynamic: a pocket is one material. Sand where a slow noise is over the threshold, and only this near the surface
    public const float SandPocketFrequency = 1f / 96f;
    public const float SandPocketThreshold = 0.2f;
    public const int SandPocketMaxBurial = 40;

    // --- Cairns (CairnGenerator): a cobblestone stack landmark on a mountain summit ---
    public static readonly bool CairnsEnabled = WorldgenSwitches.IsOn("Cairns");
    public const int CairnCellShift = 6;
    public const float CairnChance = 0.25f;

    // --- Underground pools (UndergroundPoolGenerator): water on cave floors above the lava band
    // and below the sea ---
    public static readonly bool UndergroundPoolsEnabled = WorldgenSwitches.IsOn("UndergroundPools");
    // Blocks under the column's surface a pool needs (entrances and ravine floors stay dry)
    public const int PoolBurial = 8;

    // --- Ruined pillars (RuinedPillarGenerator): broken stone-brick columns on the dry land ---
    public static readonly bool RuinedPillarsEnabled = WorldgenSwitches.IsOn("RuinedPillars");
    public const int PillarCellShift = 6;
    public const float PillarChance = 0.08f;
    public const int PillarMinHeight = 2;
    public const int PillarMaxHeight = 4;

    // --- Desert wells (DesertWellGenerator): a sandstone ring around a sunken pool ---
    public static readonly bool DesertWellsEnabled = WorldgenSwitches.IsOn("DesertWells");
    public const int WellCellShift = 7;
    public const float WellChance = 0.012f;

    // --- Ruins (RuinPlacement): hand-authored structure templates with loot chests, stamped on a hashed cell grid ---
    public static readonly bool RuinsEnabled = WorldgenSwitches.IsOn("Ruins");
    public const int RuinCellShift = 7;
    // Raised from 0.12 when the campsite, standing stones, farmstead, watchtower and desert ribcage joined the two
    // older surface ruins, so those keep about their old rate and the new ones come on top
    public const float RuinSurfaceChance = 0.3f;
    public const float RuinUndergroundChance = 0.3f;
    public const float RuinHellChance = 0.35f;
    public const float RuinSkyChance = 0.2f;
    // The same on a Dynamic world's organic islands: there are far more of them, and nearly each has level ground
    public const float RuinOrganicIslandChance = 0.043f;
    // The share of sky ruins that keep their loot chest (the rest stand with the chest left out)
    public const float RuinSkyChestChance = 0.25f;
    // The largest ground step across a surface ruin footprint, and across a sky island top under one
    public const int RuinSurfaceMaxStep = 2;
    public const int RuinSkyMaxStep = 2;
    // Rock an underground room keeps between its roof and the ground over its center
    public const int RuinUndergroundCover = 16;

    // --- Buried dungeons (DungeonPlacement): data/dungeons room-set layouts under a rope shaft from a surface entrance ---
    public static readonly bool DungeonsEnabled = WorldgenSwitches.IsOn("Dungeons");
    // Rows of ground every sampled column over a dungeon keeps above its top ceiling, so no room breaks out of a hillside
    public const int DungeonMinCover = 3;
    // Rows a dungeon's bottom floor keeps over the barrier's top
    public const int DungeonBarrierMargin = 8;
    public const int DungeonLayoutAttempts = 200;
    public const int DungeonCacheCapacity = 512;
    public const int DungeonCacheGenerations = 4;
    // A player this close to a mapped dungeon (horizontally, from its rooms, tunnels or entrance) discovers it, checked
    // this often
    public const int DungeonDiscoverRadiusBlocks = 16;
    public const float DungeonDiscoverSeconds = 1f;
    // An outpost whose hall lies deeper than this under the ground gets no shaft from a linking dungeon (OutpostShafts)
    public const int DungeonOutpostShaftMaxDepth = 60;

    // --- Basalt ruins (BasaltRuinPlacement): a basalt_ruin room-set layout in a hell hall's core, 1-3 floors, collapsed ---
    public static readonly bool BasaltRuinsEnabled = WorldgenSwitches.IsOn("BasaltRuins");
    // One hashed cell of 1 << shift blocks per hell layer may hold one; the site must land in a hall core
    public const int BasaltRuinCellShift = 7;
    public const float BasaltRuinChance = 0.45f;
    // /locate basalt_ruin searches this many cells round the query's own (StructureLocator.TryFindBasaltRuin)
    public const int BasaltRuinLocateRings = 12;
    // The farthest a ruin's rooms reach from its center column: a footprint at most 2 * extent + 1 wide
    public const int BasaltRuinMaxExtent = 34;
    // Placement tries per floor of the layout: the rooms are big, so a floor over the stairs takes more tries to seed
    public const int BasaltRuinLayoutAttempts = 200;
    // Rooms per floor at most, ground floor first (the last entry repeats); the ground floor rolls between the min and its max
    public static readonly int[] BasaltRuinMaxRooms = [8, 5, 3];
    public const int BasaltRuinMinGroundRooms = 4;
    // The most rows of basalt foundation filled down under a ground floor room to the first solid cell
    public const int BasaltRuinFoundationDepth = 12;
    // The collapse: each column keeps rows up to a smooth hashed height (a lattice every this many columns, blended),
    // at least MinKeepRows over the ground floor; the exponent skews the heights low, so the top floor is mostly gone
    public const int BasaltRuinCollapseLattice = 4;
    public const int BasaltRuinMinKeepRows = 2;
    public const float BasaltRuinCollapseExponent = 2f;
    // The share of 2x2 patches of an upper slab or ceiling fallen in, the share of floor-level air cells over a kept floor
    // holding rubble, and the share of wall basalt weathered to cobbled basalt
    public const float BasaltRuinSlabHoleChance = 0.3f;
    public const float BasaltRuinRubbleChance = 0.12f;
    public const float BasaltRuinWeatheredShare = 0.25f;
    public const int BasaltRuinCacheCapacity = 512;
    public const int BasaltRuinCacheGenerations = 4;

    // --- Waystones (WaystonePlacement): a waystone structure a short walk from a placed ruin, never on its own ---
    public static readonly bool WaystonesEnabled = WorldgenSwitches.IsOn("Waystones");
    // The share of placed ruins that get a waystone satellite
    public const float WaystoneSatelliteChance = 0.2f;
    // The share of battle towers that get a waystone in front of their entrance (WaystonePlacement.TryFindTower)
    public const float WaystoneTowerChance = 0.8f;
    // How far a tower's waystone may stray from straight out of the entrance: half-angle in radians, and extra columns of
    // distance past the clearance, both rolled per try
    public const float WaystoneTowerSpreadRadians = 0.35f;
    public const float WaystoneTowerExtraDistance = 6f;
    // The rolled distance between the ruin's center and the waystone's (pushed farther when their footprints would meet)
    public const float WaystoneMinDistance = 12f;
    public const float WaystoneMaxDistance = 30f;
    // Empty columns kept at least between a ruin's footprint and its waystone's
    public const int WaystoneRuinGap = 2;
    // Distances and directions tried in order for a waystone's site, the first that passes its realm's rule winning
    public const int WaystoneSiteTries = 3;
    // Every world has one waystone near its spawn (WaystonePlacement.TryFindSpawn): WaystoneSpawnSiteTries sites round the
    // origin at hashed angles, their distance stepping out from WaystoneSpawnMinDistance to WaystoneSpawnMaxDistance, the
    // first on level dry land winning
    public const float WaystoneSpawnMinDistance = 10f;
    public const float WaystoneSpawnMaxDistance = 72f;
    public const int WaystoneSpawnSiteTries = 64;

    // --- Geodes (GeodeGenerator): a crystal-lined hollow sphere deep in rock ---
    public static readonly bool GeodesEnabled = WorldgenSwitches.IsOn("Geodes");
    public const int GeodeCellShift = 7;
    public const float GeodeChance = 0.25f;
    // The depth band the centers sit in, and the radius range
    public const int GeodeMinY = -48;
    public const int GeodeMaxY = -16;
    public const int GeodeMinRadius = 2;
    public const int GeodeMaxRadius = 3;

    // --- Sky citadels (SkyCitadels): a ruined keep and its towers across neighboring islands, joined by plank bridges ---
    public static readonly bool CitadelsEnabled = WorldgenSwitches.IsOn("Citadels");
    public const int CitadelCellShift = 10;
    public const float CitadelChance = 0.7f;
    // The same per storey of a Dynamic world, whose close islands nearly always hold a site
    public const float CitadelDynamicChance = 0.09f;
    // How far from the cell's rolled point the keep's island may lie, and how far from the keep a tower's island
    public const int CitadelSearchRadius = 160;
    public const int CitadelLinkMaxDistance = 150;
    // The smallest island a keep and a tower stand on, and the most a bridge may climb per column it spans
    public const float CitadelMinKeepRadius = 16f;
    public const float CitadelMinTowerRadius = 8f;
    public const float CitadelMaxSlope = 0.5f;
    public const int CitadelMaxTowers = 2;
    // A bridge's fence rail is left out at this share of its columns (the ruin's gaps)
    public const float CitadelRailGapShare = 0.15f;
    public const int CitadelCacheCapacity = 256;
    public const int CitadelCacheGenerations = 4;

    // --- Cenotes (CenoteGenerator): a round sinkhole in the jungle or the savanna down to a clear pool (Dynamic only) ---
    public static readonly bool CenotesEnabled = WorldgenSwitches.IsOn("Cenotes");
    public const int CenoteCellShift = 7;
    public const float CenoteChance = 0.8f;
    // The pit's radius at its rim, its depth from the ground to the water and the pool's depth
    public const int CenoteMinRadius = 4;
    public const int CenoteMaxRadius = 7;
    public const int CenoteMinDepth = 10;
    public const int CenoteMaxDepth = 16;
    public const int CenoteMinPoolDepth = 3;
    public const int CenoteMaxPoolDepth = 6;
    // The most the ground round the rim may step from the center's, and how far round the rim no tree is planted
    public const int CenoteMaxStep = 3;
    public const int CenoteTreeMargin = 4;
    // Vine strands hung under the lip, and the share of the water's surface cells that hold a lily pad
    public const int CenoteVineStrands = 5;
    public const float CenoteLilyPadShare = 0.12f;

    // --- Desert sinkholes (DesertSinkholes): a deep banded shaft in flat desert down into a cavern (Dynamic only) ---
    // At most one per 2^DesertSinkholeCellShift-block cell, kept with DesertSinkholeChance where the site and its rim
    // ring are dry desert within DesertSinkholeMaxStep of the center's ground.
    public static readonly bool DesertSinkholesEnabled = WorldgenSwitches.IsOn("DesertSinkholes");
    public const int DesertSinkholeCellShift = 8;
    public const float DesertSinkholeChance = 0.7f;
    public const int DesertSinkholeMaxStep = 2;
    // The shaft's radius under its flared rim and how much it narrows toward its foot (a share of the radius)
    public const float DesertSinkholeMinRadius = 3f;
    public const float DesertSinkholeMaxRadius = 7f;
    public const float DesertSinkholeNarrowing = 0.12f;
    // The shaft's fall from the ground to the cavern's roof
    public const int DesertSinkholeMinDepth = 32;
    public const int DesertSinkholeMaxDepth = 56;
    // The flared, crumbly rim: how much wider the mouth is than the shaft, over how many rows it slopes in
    public const float DesertSinkholeFlare = 2f;
    public const int DesertSinkholeFlareRows = 3;
    // Strata: rows per band, how far a band's ledge steps in or out, and the wall shell the bands are laid in
    public const int DesertSinkholeBandRows = 2;
    public const float DesertSinkholeLedge = 1.1f;
    public const float DesertSinkholeShell = 2f;
    // The cavern at the foot: its height and how much wider than the shaft it opens
    public const int DesertSinkholeCavernRows = 9;
    public const float DesertSinkholeCavernWiden = 4f;
    // The tunnels leaving the cavern: how many, how long, how wide and how steeply they fall
    public const int DesertSinkholeMinTunnels = 2;
    public const int DesertSinkholeMaxTunnels = 3;
    public const int DesertSinkholeMinTunnelLength = 14;
    public const int DesertSinkholeMaxTunnelLength = 26;
    public const float DesertSinkholeTunnelRadius = 1.8f;
    public const float DesertSinkholeTunnelFall = 0.3f;
    // The green mineral stain low on one side (its half-width in radians, from what share of the fall down) and the
    // share of the cavern floor strewn with rubble
    public const float DesertSinkholeStainSpread = 0.7f;
    public const float DesertSinkholeStainFrom = 0.45f;
    public const float DesertSinkholeRubbleShare = 0.3f;
    // How far round the mouth no tree or cactus is planted
    public const int DesertSinkholeTreeMargin = 3;

    // --- Meteor craters (MeteorGenerator): a rare obsidian-lined bowl in the land ---
    public static readonly bool MeteorsEnabled = WorldgenSwitches.IsOn("Meteors");
    public const int MeteorCellShift = 8;
    public const float MeteorChance = 0.06f;
    // A crater centered in Charred land rolls against MeteorChance times this (MeteorGenerator.TryGetCrater),
    // so obsidian-lined bowls pock the volcanic province; every other crater is unchanged
    public const float MeteorCharredChanceFactor = 5f;

    // --- Lava lake crust (LavaPoolCrust): a Charred lava lake's bed and banks are obsidian ---
    // How far above the lava's surface a bank's top may stand and still take the crust (a pond's banks sit at
    // least LakeBankDepth above its surface); a higher bank is a cliff the lava does not lap
    public const int LavaCrustBankRise = 3;
    public const int MeteorMinRadius = 4;
    public const int MeteorMaxRadius = 7;
    // Bowl depth per block inside the rim: the center is radius * this deep
    public const float MeteorBowlSlope = 0.6f;

    // --- Hot springs (HotSpringGenerator): a sulfur-floored bowl in cold biomes whose water never freezes ---
    public static readonly bool HotSpringsEnabled = WorldgenSwitches.IsOn("HotSprings");
    public const int SpringCellShift = 7;
    public const float SpringChance = 0.3f;
    public const float SpringMinCold = 0.5f;
    // A bowl's nominal radius runs from the min to the max along u^SpringSizeSkew of a hashed u, so most springs are
    // small pools and a few are wide
    public const float SpringMinRadius = 2f;
    public const float SpringMaxRadius = 9.5f;
    public const float SpringSizeSkew = 3f;
    // The farthest share of the radius the lobed outline moves in or out, and the per-column rim jitter in blocks
    public const float SpringLobing = 0.3f;
    public const float SpringRimJitter = 0.6f;
    // A bowl's depth at its center: SpringDepthBase + radius * SpringDepthPerRadius, at most SpringMaxDepth (never past
    // the reach of the sulfur under it, its heatsWater, so all of a spring's water is hot)
    public const float SpringDepthBase = 1f;
    public const float SpringDepthPerRadius = 0.33f;
    public const float SpringMaxDepth = 4f;
    // The chance of a second, smaller bowl overlapping the first, its radius as a share of the first's, and its
    // center's distance from the first's as a share of the first's radius
    public const float SpringTwinChance = 0.35f;
    public const float SpringTwinMinShare = 0.45f;
    public const float SpringTwinShareSpan = 0.3f;
    public const float SpringTwinMinOffset = 0.6f;
    public const float SpringTwinOffsetSpan = 0.3f;
    // The bank round the water: it rises SpringBankSlope blocks per block past the outline for SpringBankWidth blocks
    // plus SpringBankPerRadius per block of radius, cutting any ground over it, so a spring never stands in a pit walled
    // by its own carve; a site whose footprint holds ground higher over the water than its bank is wide is too steep,
    // and is tried again smaller (down to SpringMinRadius, SpringShrinkStep of the radius at a time) before it is refused
    public const int SpringBankWidth = 3;
    public const float SpringBankPerRadius = 0.4f;
    public const float SpringBankSlope = 1f;
    public const float SpringShrinkStep = 0.75f;

    // --- Sea stacks (SeaStackGenerator): rock pillars in the shallow ocean ---
    public static readonly bool SeaStacksEnabled = WorldgenSwitches.IsOn("SeaStacks");
    public const int SeaStackCellShift = 6;
    public const float SeaStackChance = 0.25f;
    public const int SeaStackRadius = 2;
    // How shallow the ocean must be for a stack, and how high its top rises above the sea
    public const int SeaStackShallowDepth = 6;
    public const int SeaStackMinHeight = 3;
    public const int SeaStackMaxHeight = 6;
    // Dynamic stacks: the footprint ellipse's stretch and the blocks dropped per block from the center
    public const float SeaStackMaxStretch = 1.7f;
    public const float SeaStackMinSteepness = 0.8f;
    public const float SeaStackMaxSteepness = 2.2f;

    // --- Dynamic submerged ocean rock ---
    // The deep-floor relief (OceanRelief): hills, ridge ranges and seamounts raise the heightmap.
    // The whole raise fades in over these depth and ocean-weight bands and stays this far under the sea.
    public const int OceanReliefMinDepth = 20;
    public const int OceanReliefFullDepth = 28;
    public const float OceanReliefFullOceanWeight = 0.58f;
    public const int OceanReliefTopClearance = 4;
    // Rolling hills everywhere in the admitted deep
    public const float OceanHillFrequency = 1f / 90f;
    public const float OceanHillHeight = 10f;
    // Ridge ranges: a warped ridged noise under a rare mask; the crest dips to this share in hill lows
    public const float OceanRidgeFrequency = 1f / 260f;
    public const float OceanRidgeWarpFrequency = 1f / 180f;
    public const float OceanRidgeWarpAmplitude = 45f;
    public const float OceanRidgeMaskFrequency = 1f / 700f;
    public const float OceanRidgeMaskStart = 0.05f;
    public const float OceanRidgeMaskEnd = 0.4f;
    public const float OceanRidgeHeight = 30f;
    public const float OceanRidgeSharpness = 3f;
    public const float OceanRidgeCrestDip = 0.55f;
    // Seamounts: one jittered site per cell at most, each with its own size, heading, stretch and profile
    public const int OceanSeamountCellShift = 7;
    public const float OceanSeamountChance = 0.45f;
    public const float OceanSeamountMinRadius = 16f;
    public const float OceanSeamountMaxRadius = 52f;
    // The tallest a mount may stand, as a share of its radius
    public const float OceanSeamountMaxAspect = 0.8f;
    public const int OceanSeamountMinTop = -36;
    public const int OceanSeamountMaxTop = -6;
    public const float OceanSeamountMaxStretch = 1.8f;
    public const float OceanSeamountMinExponent = 0.7f;
    public const float OceanSeamountMaxExponent = 1.8f;
    // The column warp bending every outline, and the detail noise that makes it ragged
    public const float OceanSeamountWarpFrequency = 1f / 60f;
    public const float OceanSeamountWarpAmplitude = 8f;
    public const float OceanDetailFrequency = 1f / 22f;
    public const float OceanSeamountRoughness = 0.18f;
    // Shares of the flat-topped and the stepped profiles; the rest are rounded peaks
    public const float OceanSeamountGuyotShare = 0.3f;
    public const float OceanSeamountTerraceShare = 0.3f;
    public const float OceanSeamountGuyotOvershoot = 1.6f;
    public const float OceanSeamountTerraceStep = 4f;
    public const float OceanSeamountTerraceRiserStart = 0.6f;
    // The 3D formations (OceanFormations): rock added into the water over the deep floor, in regional patches.
    // Lattice spacing of its 3D fields (a power of two dividing the chunk size)
    public const int OceanFormationStride = 4;
    // The regional mask: formations stand only where this low-frequency noise passes the ramp
    public const float OceanFormationRegionFrequency = 1f / 520f;
    public const float OceanFormationRegionStart = 0.12f;
    public const float OceanFormationRegionEnd = 0.45f;
    // The floor depth band the strength fades in over, how high a full-strength column reaches over its
    // floor, the sea cells left open above, and the floor depth from which the rock is charred stone
    public const int OceanFormationMinDepth = 18;
    public const int OceanFormationFullDepth = 30;
    public const float OceanFormationReach = 26f;
    public const int OceanFormationTopClearance = 3;
    public const int OceanFormationCharredDepth = 85;
    // Formation tops wear their habitat's floor (or gravel) where the ocean detail noise is at or above this
    public const float OceanFormationCapPatch = -0.15f;
    // Shelves: a y-squashed noise against a threshold that climbs by the falloff from the floor to the reach
    public const float OceanShelfFrequency = 1f / 30f;
    public const float OceanShelfYScale = 0.9f;
    public const float OceanShelfThreshold = 0.08f;
    public const float OceanShelfFalloff = 0.72f;
    // The per-column 2D anchor mixed into the shelf noise by this share, which keeps shelves standing on a mound
    public const float OceanShelfAnchorFrequency = 1f / 26f;
    public const float OceanShelfAnchorShare = 0.45f;
    // Arches: a tube of this radius (in noise units) around two fields' common zero, where the mode noise allows
    public const float OceanArchFrequency = 1f / 58f;
    public const float OceanArchYScale = 1.3f;
    public const float OceanArchRadius = 0.13f;
    public const float OceanFormationModeFrequency = 1f / 300f;
    public const float OceanArchModeStart = -0.2f;
    public const float OceanArchModeEnd = 0.3f;
    // The sea floor's cover (OceanSediments, OceanSediment): how many cells deep it lies and the
    // shallowest floor that takes any (shallower is the beach's own sand)
    public const int OceanSedimentDepth = 3;
    public const int OceanSedimentMinDepth = 2;
    // A floor stepping this many blocks to a neighbor is bare rock; one block may hold scree
    // (gravel) where the patch noise is above the scree value
    public const int OceanRockSlope = 2;
    public const float OceanScreePatch = 0.35f;
    // Outcrop regions: flat ground is bare stone where this low-frequency noise is above the threshold
    public const float OceanRockRegionFrequency = 1f / 150f;
    public const float OceanRockRegionThreshold = 0.5f;
    // The depth zones (shelf, slope, basin, then the abyss), their borders shifted by up to the dither
    public const float OceanSedimentPatchFrequency = 1f / 26f;
    public const float OceanSedimentZoneDither = 7f;
    public const float OceanShelfDepth = 20f;
    public const float OceanSlopeDepth = 45f;
    public const float OceanBasinDepth = 85f;
    // Patch-noise values past which a zone's main cover gives way to its minor ones (the second of
    // each pair is compared negated): shelf sand to shell sand / gravel, slope mud to clay / sand,
    // basin mud to silt / gravel
    public const float OceanShellSandPatch = 0.4f;
    public const float OceanShelfGravelPatch = 0.5f;
    public const float OceanClayPatch = 0.1f;
    public const float OceanSlopeSandPatch = 0.45f;
    public const float OceanBasinSiltPatch = 0.3f;
    public const float OceanBasinGravelPatch = 0.55f;
    // Ocean habitats (OceanHabitatField.Classify) of the Dynamic sea floor: no habitat under water
    // shallower than the minimum depth; at or below the cold-shelf warmth the shelf is bare; warm
    // water at or above the reef warmth makes reef down to its depth; milder water makes a meadow
    // down to its depth; anything deeper is the deep plain
    public const int OceanHabitatMinDepth = 3;
    public const float OceanColdShelfMaxWarmth = 0.42f;
    public const float OceanReefMinWarmth = 0.58f;
    public const int OceanReefMaxDepth = 24;
    public const int OceanMeadowMaxDepth = 40;
    // Habitat floors (coral, sea moss, glow moss) cover their habitat only where the ocean detail
    // noise is at or above this, so the sediment shows between their patches
    public const float OceanHabitatFloorPatch = 0f;
    // Kelp forests (OceanFlora): the patch noise and its ramp, the share of a full-strength patch's
    // columns that grow a stalk, the floor depth band, the stalk height range and the open water left over it
    public const float OceanKelpForestFrequency = 1f / 70f;
    public const float OceanKelpForestStart = 0.1f;
    public const float OceanKelpForestEnd = 0.45f;
    public const float OceanKelpDensity = 0.3f;
    public const int OceanKelpMinDepth = 6;
    public const int OceanKelpMaxDepth = 44;
    public const int OceanKelpMinHeight = 2;
    public const int OceanKelpMaxHeight = 16;
    public const int OceanKelpSurfaceClearance = 3;
    // Seagrass meadows: the same for the one-cell blades on the shallower floor
    public const float OceanSeagrassMeadowFrequency = 1f / 45f;
    public const float OceanSeagrassMeadowStart = -0.05f;
    public const float OceanSeagrassMeadowEnd = 0.35f;
    public const float OceanSeagrassDensity = 0.55f;
    public const int OceanSeagrassMinDepth = 3;
    public const int OceanSeagrassMaxDepth = 22;
    // The chance that a reef floor column with coral under it and around it grows a coral mound
    public const float OceanCoralMoundChance = 0.12f;
    // The deep plain's floor glows only in warm water this deep or deeper
    public const float OceanGlowMossMinWarmth = 0.53f;
    public const int OceanGlowMossMinDepth = 40;

    // --- Oases (OasisGenerator): a green pocket deep in the desert, its own pond and palm ---
    public static readonly bool OasesEnabled = WorldgenSwitches.IsOn("Oases");
    public const int OasisCellShift = 7;
    public const float OasisChance = 0.25f;
    // The pond: a lobed outline (Shapes/LobedOutline) of this nominal radius, its lobes reaching this share of it in
    // or out, and each column's rim pushed up to this many blocks in or out by a hashed jitter
    public const float OasisPondRadius = 9f;
    public const float OasisPondLobing = 0.35f;
    public const float OasisPondRimJitter = 0.6f;
    // The pond's floor: one under the surface at the rim, a block deeper per this many blocks inward, at most the depth
    public const float OasisPondDeepening = 2.5f;
    public const int OasisMaxDepth = 4;
    // The sandy bank between the water and the green: its width runs from the min to min + span round the pond
    public const float OasisBankMin = 0.6f;
    public const float OasisBankSpan = 3f;
    // The green ring beyond the bank (its width lobed by this share), then the fade back into the desert
    public const float OasisGreenWidth = 9f;
    public const float OasisGreenLobing = 0.35f;
    public const float OasisFadeWidth = 8f;
    // The land the oasis levels round its pond: one over the water at the bank, rising this much a block outward,
    // and blended back to the natural ground from this share of the green ring out to the footprint's end
    public const float OasisBankRise = 0.12f;
    public const float OasisFlatShare = 0.6f;
    // The whole footprint's bounding radius round the center: the farthest pond rim, bank, green and fade
    public const int OasisRadius = (int)(OasisPondRadius * (1f + OasisPondLobing) + OasisPondRimJitter
                                         + OasisBankMin + OasisBankSpan + OasisGreenWidth * (1f + OasisGreenLobing)
                                         + OasisFadeWidth) + 1;
    // The flora (OasisFlora): the share of the full-lush columns that grow a plant, and of the bank's
    public const float OasisFloraDensity = 0.8f;
    public const float OasisBankFloraDensity = 0.15f;
    // The bank rocks: the share of bank columns that seat a rock cluster
    public const float OasisRockChance = 0.035f;
    // The share of the pond's shallow edge columns that grow a reed
    public const float OasisReedShare = 0.55f;
    // The share of those reedy patches that grow papyrus instead
    public const float OasisPapyrusShare = 0.45f;
    // The wetness the tint climate leans to over a lush oasis (0 dry, 1 wet), so its grass and fronds read green
    public const float OasisTintWetness = 0.95f;
}
