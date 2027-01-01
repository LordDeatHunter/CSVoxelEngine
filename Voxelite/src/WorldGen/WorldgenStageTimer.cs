using System;
using System.Diagnostics;

namespace VoxelEngine.WorldGen;

/// <summary>
/// A test and probe seam that charges the wall time of <see cref="ChunkTerrainFill.GenerateBlockData"/>
/// to its stages: each <see cref="Mark"/> charges everything since the previous mark (or
/// <see cref="Begin"/>) to the stage just marked, so the stages sum to the whole call. The caller
/// passes it explicitly, so the generation workers never see one; production passes null and pays
/// one null check per stage. Not thread-safe: use one instance per thread. The
/// <see cref="Stage.Water"/> stage is marked only while <see cref="WorldGenerationConfig.WaterEnabled"/>;
/// every other stage is marked once on every filled chunk, an early-out chunk (entirely above
/// the terrain and any water) marks only <see cref="Stage.Columns"/>, one of those in a sky layer's band
/// marks <see cref="Stage.Columns"/>, <see cref="Stage.Clouds"/>, <see cref="Stage.CloudSea"/>,
/// <see cref="Stage.SkyIslands"/>, <see cref="Stage.SkyTrees"/>, <see cref="Stage.RuinsSky"/>, <see cref="Stage.WaystonesSky"/>,
/// <see cref="Stage.Citadels"/>, <see cref="Stage.Gardens"/>, <see cref="Stage.Homes"/>, <see cref="Stage.CloudBatches"/>,
/// <see cref="Stage.SolidCount"/> and <see cref="Stage.FluidFrontier"/>, and a chunk wholly in hell marks
/// only <see cref="Stage.Columns"/>, <see cref="Stage.Hell"/>, <see cref="Stage.Vulcanite"/>, <see cref="Stage.HellTrees"/>,
/// <see cref="Stage.HellFormations"/>, <see cref="Stage.RuinsHell"/>,
/// <see cref="Stage.WaystonesHell"/>, <see cref="Stage.RuinsBasalt"/>, <see cref="Stage.FormationRocks"/>, <see cref="Stage.SolidCount"/> and
/// <see cref="Stage.FluidFrontier"/>.
/// </summary>
internal sealed class WorldgenStageTimer
{
    /// <summary>The stages of <see cref="ChunkTerrainFill.GenerateBlockData"/>, in production order.</summary>
    internal enum Stage
    {
        /// <summary>The chunk's own ColumnCache.Get, SurfaceMinY, the neighborhood MaxHeight scan (tree and scenery reach) and needsWater.</summary>
        Columns,
        /// <summary>The ColumnCache.GenerateColumn loop.</summary>
        Fill,
        /// <summary>CaveBiomes.Fill, the per-cell cave biome map every cave consumer reads.</summary>
        CaveBiomeMap,
        /// <summary>ChamberCaves.Carve (Dynamic only).</summary>
        Chambers,
        /// <summary>NoiseCaves.Carve.</summary>
        NoiseCaves,
        /// <summary>WormCarver.Carve.</summary>
        WormCaves,
        /// <summary>JungleShafts.Stamp.</summary>
        JungleShafts,
        /// <summary>SeaCliffCarver.Stamp.</summary>
        SeaCliffs,
        /// <summary>The <see cref="Features.Underground.OreHostScan"/> the vein ores share (<see cref="Features.Underground.OreVeins"/>).</summary>
        OreHosts,
        /// <summary>MalachiteGenerator.Stamp.</summary>
        Malachite,
        /// <summary>CoalGenerator.Stamp.</summary>
        Coal,
        /// <summary>HematiteGenerator.Stamp.</summary>
        Hematite,
        /// <summary>TinGenerator.Stamp.</summary>
        Tin,
        /// <summary>LayeredOres.Stamp.</summary>
        LayeredOres,
        /// <summary>BiomeOres.Stamp.</summary>
        BiomeOres,
        /// <summary>CaveOres.Stamp.</summary>
        CaveOres,
        /// <summary>RockSaltGenerator.Stamp.</summary>
        RockSalt,
        /// <summary>FillWater (marked only while water is enabled).</summary>
        Water,
        /// <summary>StampMud.</summary>
        Mud,
        /// <summary>LavaGenerator.Stamp.</summary>
        Lava,
        /// <summary>SulfurDeposits.StampScorch: the scorchlands' sulfur crusts and mounds.</summary>
        Sulfur,
        /// <summary>BambooStamp.Stamp: the bamboo groves' litter and culms (Dynamic only).</summary>
        Bamboo,
        /// <summary>TreeGenerator.Stamp.</summary>
        Trees,
        /// <summary>FallenLogGenerator.Stamp.</summary>
        FallenLogs,
        /// <summary>BoulderGenerator.Stamp.</summary>
        Boulders,
        /// <summary>CairnGenerator.Stamp.</summary>
        Cairns,
        /// <summary>RuinedPillarGenerator.Stamp.</summary>
        RuinedPillars,
        /// <summary>DesertWellGenerator.Stamp.</summary>
        DesertWells,
        /// <summary>DesertSkeletons.Stamp.</summary>
        DesertSkeletons,
        /// <summary>FossilSites.StampDesert; those of the underground jungle count with it.</summary>
        Fossils,
        /// <summary>RuinPlacement.StampSurface.</summary>
        RuinsSurface,
        /// <summary>WaystonePlacement.StampSurface.</summary>
        WaystonesSurface,
        /// <summary>GeodeGenerator.Stamp.</summary>
        Geodes,
        /// <summary>MeteorGenerator.Stamp.</summary>
        Meteors,
        /// <summary>CenoteGenerator.Stamp: the sinkholes down to their pools.</summary>
        Cenotes,
        /// <summary>ReedGenerator.Stamp.</summary>
        Reeds,
        /// <summary>LilyPadGenerator.Stamp.</summary>
        LilyPads,
        /// <summary>WetlandFlora.Stamp: the swamp and mangrove pools, banks and root tangles.</summary>
        Wetlands,
        /// <summary>GlowMushroomGenerator.Stamp.</summary>
        GlowMushrooms,
        /// <summary>CaveFormationGenerator.Stamp.</summary>
        CaveFormations,
        /// <summary>GravelPocketGenerator.Stamp.</summary>
        GravelPockets,
        /// <summary>UndergroundPoolGenerator.Stamp.</summary>
        UndergroundPools,
        /// <summary>CaveBiomes.Stamp, from the map <see cref="CaveBiomeMap"/> filled.</summary>
        CaveBiomes,
        /// <summary>VolcanoStamp restores the owned caldera after strata and before underground structures.</summary>
        Volcano,
        /// <summary>Dynamic 3D ocean rock (shelves and arches) after volcano ownership.</summary>
        OceanFormations,
        /// <summary>Dynamic source-water-closed coral mounds and dominant ocean floor materials.</summary>
        OceanHabitats,
        /// <summary>CoastFeatures.Stamp: the Dynamic skerries, stacks, arches and islets off a coast.</summary>
        CoastFeatures,
        /// <summary>CaveDressing.Stamp: scattered webs, vines, loam and ice.</summary>
        CaveDressing,
        /// <summary>CaveMinerals.Stamp: saltpeter crust and magnetite piles.</summary>
        CaveMinerals,
        /// <summary>DesertSinkholes.Stamp: the banded shafts, their caverns and tunnels.</summary>
        DesertSinkholes,
        /// <summary>UnderJungleStamp.Stamp: the great cavern land under the jungles, with its trees.</summary>
        UnderJungle,
        /// <summary>SpiderDenStamp.Stamp: the dens' cavern, cracks and dressing.</summary>
        SpiderDens,
        /// <summary>OutpostStamp.Stamp: the outposts' hall, galleries, bridges and huts.</summary>
        Outposts,
        /// <summary>RuinPlacement.StampUnderground.</summary>
        RuinsUnderground,
        /// <summary>WaystonePlacement.StampUnderground.</summary>
        WaystonesUnderground,
        /// <summary>DungeonPlacement.Stamp: the buried room-set dungeons, their shafts and entrances.</summary>
        Dungeons,
        /// <summary>RailTunnelStamp.Stamp: the old railways' tunnels, trestles and stations.</summary>
        RailTunnels,
        /// <summary>HillOutcropStamp.Stamp: the tilted stone ribs and rounded stones on grassy slopes.</summary>
        HillOutcrops,
        /// <summary>BigBoulderStamp.Stamp: the big lone boulders and their clusters.</summary>
        BigBoulders,
        /// <summary>IceSpikeGenerator.Stamp.</summary>
        IceSpikes,
        /// <summary>SnowGenerator.StampGround and StampCanopy.</summary>
        Snow,
        /// <summary>PebbleGenerator.Stamp.</summary>
        Pebbles,
        /// <summary>StickGenerator.Stamp.</summary>
        Sticks,
        /// <summary>CottonGenerator.Stamp.</summary>
        Cotton,
        /// <summary>WildCropGenerator.Stamp.</summary>
        WildCrops,
        /// <summary>WheatFields.Stamp, the wild wheat fields (Dynamic only).</summary>
        WheatFields,
        /// <summary>DesertFloraGenerator.Stamp.</summary>
        DesertFlora,
        /// <summary>BeachProps.Stamp, the wide beaches' shells, driftwood and grass (Dynamic only).</summary>
        BeachProps,
        /// <summary>RiverCountryFlora.Stamp, the plants of the jungle's river country (Dynamic only).</summary>
        RiverCountry,
        /// <summary>JungleBushGenerator.Stamp.</summary>
        JungleBushes,
        /// <summary>FlowerGenerator.Stamp.</summary>
        Flowers,
        /// <summary>FoliageGenerator.Stamp.</summary>
        Foliage,
        /// <summary>OasisFlora.Stamp: the oasis's undergrowth, flowers and bank rocks.</summary>
        Oasis,
        /// <summary>CliffVineGenerator.Stamp and MegaArchVines.Stamp (Dynamic only).</summary>
        CliffVines,
        /// <summary>EarthPillarStamp: the earth pillars' stone strata and cobwebbed alcoves (Uplands).</summary>
        EarthPillars,
        /// <summary>WaterfallStamp.Stamp, the springs and falls (Dynamic only).</summary>
        Waterfalls,
        /// <summary>ElevatedWaterSeal.Stamp, the plugs beside and under water above the sea level (Dynamic only).</summary>
        WaterSeal,
        /// <summary>TowerPlacement.Stamp, the battle towers.</summary>
        Towers,
        /// <summary>IglooSites.Stamp, the frost lands' igloos.</summary>
        Igloos,
        /// <summary>ShipwreckSites.Stamp, the wide beaches' shipwrecks (Dynamic only).</summary>
        Shipwrecks,
        /// <summary>PyramidPlacement.Stamp, the desert pyramids (Dynamic only).</summary>
        Pyramids,
        /// <summary>JungleShrinePlacement.Stamp, the jungle shrines and the ways down under them (Dynamic only).</summary>
        JungleShrines,
        /// <summary>CloudPatchGenerator.Stamp.</summary>
        Clouds,
        /// <summary>CloudSeaGenerator.Stamp.</summary>
        CloudSea,
        /// <summary>SkyIslandGenerator.Stamp.</summary>
        SkyIslands,
        /// <summary>SkyTrees.Stamp (the trees grown on a cache miss included).</summary>
        SkyTrees,
        /// <summary>RuinPlacement.StampSky.</summary>
        RuinsSky,
        /// <summary>WaystonePlacement.StampSky.</summary>
        WaystonesSky,
        /// <summary>SkyCitadels.Stamp: the keeps, towers and bridges across the islands.</summary>
        Citadels,
        /// <summary>GardenPlacement.Stamp, the Lost Gardens (Dynamic only; the giant tree grown on a cache miss included).</summary>
        Gardens,
        /// <summary>SkyHomes.Stamp: the sky people's homes, shrines and hamlets.</summary>
        Homes,
        /// <summary>SkyCloudBatches.Stamp: the chunky clouds between the sky islands.</summary>
        CloudBatches,
        /// <summary>BarrierGenerator.Stamp.</summary>
        Barrier,
        /// <summary>HellGenerator.Stamp.</summary>
        Hell,
        /// <summary>VulcaniteGenerator.Stamp, over the barrier band's and hell's basalt, and hell's sulfur pockets.</summary>
        Vulcanite,
        /// <summary>HellTrees.Stamp (the trees grown on a cache miss included).</summary>
        HellTrees,
        /// <summary>CaveFormationChains.Stamp in hell's caverns (Dynamic).</summary>
        HellFormations,
        /// <summary>RuinPlacement.StampHell.</summary>
        RuinsHell,
        /// <summary>WaystonePlacement.StampHell.</summary>
        WaystonesHell,
        /// <summary>BasaltRuinPlacement.Stamp.</summary>
        RuinsBasalt,
        /// <summary>CaveFormationRocks.Apply: every formation chain takes its root's rock (Dynamic).</summary>
        FormationRocks,
        /// <summary>The palette build (ChunkBlocks.FromDense) and the solid count.</summary>
        SolidCount,
        /// <summary>ScanFluidFrontier.</summary>
        FluidFrontier,
    }

    /// <summary>The number of <see cref="Stage"/> values.</summary>
    internal const int StageCount = (int)Stage.FluidFrontier + 1;

    private readonly long[] _ticks = new long[StageCount];
    private readonly int[] _marks = new int[StageCount];
    private long _last;

    /// <summary>
    /// A test seam called at the end of every <see cref="Mark"/> with the stage just marked, so a
    /// test can snapshot the chunk after each stage. Its own time is charged to the following
    /// stage, which is why the cost probe never sets it.
    /// </summary>
    internal Action<Stage>? AfterMark { get; init; }

    /// <summary>Starts the clock at <paramref name="timestamp"/> (a <see cref="Stopwatch.GetTimestamp"/> value).</summary>
    internal void Begin(long timestamp) => _last = timestamp;

    /// <summary>Charges the time since the previous mark to <paramref name="stage"/>.</summary>
    internal void Mark(Stage stage)
    {
        var now = Stopwatch.GetTimestamp();
        _ticks[(int)stage] += now - _last;
        _marks[(int)stage]++;
        _last = now;
        AfterMark?.Invoke(stage);
    }

    /// <summary>The <see cref="Stopwatch"/> ticks charged to <paramref name="stage"/> since the last <see cref="Clear"/>.</summary>
    internal long TicksOf(Stage stage) => _ticks[(int)stage];

    /// <summary>How often <paramref name="stage"/> was marked since the last <see cref="Clear"/>.</summary>
    internal int MarksOf(Stage stage) => _marks[(int)stage];

    /// <summary>Zeroes every stage's ticks and marks.</summary>
    internal void Clear()
    {
        Array.Clear(_ticks);
        Array.Clear(_marks);
    }
}
