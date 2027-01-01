using System;
using System.Collections.Generic;
using System.Threading;
using Voxelite.Chunks;
using Voxelite.WorldGen;
using Voxelite.WorldGen.Arches;
using Voxelite.WorldGen.Caves;
using Voxelite.WorldGen.Chambers;
using Voxelite.WorldGen.Coast;
using Voxelite.WorldGen.Dens;
using Voxelite.WorldGen.Features;
using Voxelite.WorldGen.Desert;
using Voxelite.WorldGen.Features.Underground;
using Voxelite.WorldGen.Fossils;
using Voxelite.WorldGen.Frost;
using Voxelite.WorldGen.Funky;
using Voxelite.WorldGen.Garden;
using Voxelite.WorldGen.Ranges;
using Voxelite.WorldGen.RiverCountry;
using Voxelite.WorldGen.Hell;
using Voxelite.WorldGen.Mires;
using Voxelite.WorldGen.Karst;
using Voxelite.WorldGen.Hell.BasaltRuins;
using Voxelite.WorldGen.Ocean;
using Voxelite.WorldGen.Outposts;
using Voxelite.WorldGen.Pyramids;
using Voxelite.WorldGen.RailTunnels;
using Voxelite.WorldGen.Sky;
using Voxelite.WorldGen.Sky.Ground;
using Voxelite.WorldGen.Sky.Islands;
using Voxelite.WorldGen.Sky.Wonders;
using Voxelite.WorldGen.Uplands;
using Voxelite.WorldGen.Structures;
using Voxelite.WorldGen.Trees;
using Voxelite.WorldGen.Volcanoes;
using Voxelite.WorldGen.Scorch;
using Voxelite.WorldGen.Anomalies;
using Voxelite.WorldGen.DryTowers;
using Voxelite.WorldGen.LeaningRocks;
using Voxelite.WorldGen.Monoliths;
using Voxelite.WorldGen.DesertRocks;
using Voxelite.WorldGen.Spires;
using Voxelite.WorldGen.Water;
using Voxelite.WorldGen.Water.Grand;
using Voxelite.WorldGen.Structures.Dungeons;
using Voxelite.WorldGen.Sky.Homes;
using Voxelite.WorldGen.Structures.Citadels;
using Voxelite.WorldGen.UnderJungle;
using Voxelite.WorldGen.Wetlands;

namespace Voxelite;

/// <summary>
/// The world seed as runtime state. Every worldgen noise channel and hash derives from
/// <see cref="WorldGenerationConfig.Seed"/>, which reads <see cref="Value"/>; <see cref="Apply"/>
/// switches it between worlds and rebuilds everything that was derived from the old one.
/// </summary>
/// <remarks>
/// Worldgen statics are read unsynchronized by the chunk-generation workers, the LOD workers and
/// the mesh runners, so a swap is legal only while no <see cref="World"/> exists and all of those
/// threads have been stopped and joined. The writes are then published to the next world's
/// workers by <c>Thread.Start</c> (and were fenced from the old ones by <c>Thread.Join</c>), so no
/// field here needs to be volatile. Worldgen content (the block ids the generators resolve in
/// their static constructors) must already be loaded when <see cref="Apply"/> runs.
/// </remarks>
public static class WorldSeed
{
    /// <summary>The seed every run starts with, and the one tests and scripted runs rely on.</summary>
    public const int Default = 1337;

    private static int _value = Default;
    private static WorldGenProfile _profile = WorldGenProfile.Legacy;
    private static int _liveWorlds;
    private static readonly List<Func<bool>> _unfinished = [];

    /// <summary>The current world seed.</summary>
    public static int Value => _value;

    /// <summary>The generation recipe published to the next world's workers by <see cref="Apply(int, WorldGenProfile)"/>.</summary>
    public static WorldGenProfile Profile => _profile;

    /// <summary>Registers a live world; <see cref="Apply"/> refuses to run until it ends.</summary>
    internal static void BeginWorld() => Interlocked.Increment(ref _liveWorlds);

    /// <summary>
    /// Ends a world registered by <see cref="BeginWorld"/>, after its generation and LOD workers
    /// are joined and its mesh work is drained. The last world releases the derivable column values
    /// while the process is between worlds; the next <see cref="Apply"/> clears them again even
    /// when it selects the same seed.
    /// </summary>
    /// <remarks>
    /// Lifecycle transitions and direct worldgen readers (including calls made without a World)
    /// must be serialized by the caller, just as for <see cref="Apply"/>. The live-world count
    /// distinguishes owners; it does not make a concurrent BeginWorld or cache read safe here.
    /// </remarks>
    internal static void EndWorld()
    {
        if (Interlocked.Decrement(ref _liveWorlds) == 0)
        {
            ColumnCache.Reset();
            TerrainErg.ResetCache();
            TerrainMesas.ResetCache();
            VolcanoSites.ResetCache();
            CaveLavaLakes.ResetCache();
        }
    }

    /// <summary>
    /// Keeps the rest of a teardown whose worker outlived its join: <paramref name="finish"/> joins again and, once
    /// everything has ended, releases the world and calls <see cref="EndWorld"/>, returning true. The next
    /// <see cref="Apply(int, WorldGenProfile)"/> runs it, so one slow teardown does not lock the seed for good. Main thread.
    /// </summary>
    internal static void FinishLater(Func<bool> finish) => _unfinished.Add(finish);

    /// <summary>Whether any world is registered, which makes <see cref="Apply"/> illegal.</summary>
    public static bool WorldIsLive => Volatile.Read(ref _liveWorlds) > 0;

    /// <summary>
    /// Sets the world seed, rebuilds every worldgen noise from it and clears every worldgen cache.
    /// It always does the full reset, even when <paramref name="seed"/> equals the current seed,
    /// because a different world sharing the seed still needs the previous world's derived state
    /// thrown away.
    /// </summary>
    /// <exception cref="InvalidOperationException">A world is live.</exception>
    public static void Apply(int seed) => Apply(seed, WorldGenProfile.Legacy);

    /// <summary>
    /// Selects a seed and generation profile together while no world is live. The full reseed and
    /// cache reset runs even when both values match the previous world, so no derived data leaks.
    /// </summary>
    /// <exception cref="InvalidOperationException">A world is live.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The profile is not supported.</exception>
    public static void Apply(int seed, WorldGenProfile profile)
    {
        _unfinished.RemoveAll(finish => finish());
        if (WorldIsLive)
            throw new InvalidOperationException(
                "WorldSeed.Apply is legal only while no World exists: stop and join the chunk-generation " +
                "and LOD workers and drain the mesh runners first (worldgen statics are read " +
                "unsynchronized on those threads)");

        if (profile is not (WorldGenProfile.Legacy or WorldGenProfile.Dynamic))
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unsupported world generation profile");

        _value = seed;
        _profile = profile;

        TerrainNoise.Reseed();
        FunkyTerrain.Reseed();
        ScorchRelief.Reseed();
        FrostTerrain.Reseed();
        ExtremeRanges.Reseed();
        RockTowers.Reseed();
        WildMassifs.Reseed();
        CraggyRanges.Reseed();
        WorldGen.Prows.CliffProw.Reseed();
        TrailRanges.Reseed();
        WorldGen.Alps.AlpineRegions.Reseed();
        SeaCliffs.Reseed();
        NoiseCaves.Reseed();
        OceanFormations.Reseed();
        OceanFlora.Reseed();
        OceanSediments.Reseed();
        CoalGenerator.Reseed();
        MalachiteGenerator.Reseed();
        HematiteGenerator.Reseed();
        TinGenerator.Reseed();
        LayeredOres.Reseed();
        BiomeOres.Reseed();
        RockSaltGenerator.Reseed();
        VulcaniteGenerator.Reseed();
        SulfurDeposits.Reseed();
        BarrierGenerator.Reseed();
        HellGenerator.Reseed();
        HellBiomes.Reseed();
        HellHalls.Reseed();
        CaveBiomes.Reseed();
        CaveOres.Reseed();
        CloudPatchGenerator.Reseed();
        CloudSeaGenerator.Reseed();
        SkyIslands.Reseed();
        SkyBiomeField.Reseed();
        SkyWoods.Reseed();
        SkyCover.Reseed();
        SkyGravel.Reseed();
        LavaGenerator.Reseed();
        PebbleGenerator.Reseed();
        SnowGenerator.Reseed();
        FoliageGenerator.Reseed();
        MeadowGrass.Reseed();
        MeadowFlowers.Reseed();
        WheatFields.Reseed();
        JungleMud.Reseed();
        JungleRivers.Reseed();
        RiverCountryFlora.Reseed();
        DoubleHills.Reseed();
        Wetland.Reseed();
        GravelPocketGenerator.Reseed();
        CoastShores.Reseed();
        WideBeaches.Reseed();
        CoastFeatures.Reseed();

        // Every cached value is a function of (key, seed, profile), so all of them are wrong now.
        ColumnCache.Reset();
        TerrainErg.ResetCache();
        TerrainMesas.ResetCache();
        WormCarver.ResetCellCache();
        GroundPoints.ResetCache();
        ExtraDens.Withhold([]);
        UnderJungleLand.ResetCache();
        FossilSites.ResetCache();
        ChamberSites.ResetCache();
        OutpostSites.ResetCache();
        OutpostPlans.ResetCache();
        RailNodes.ResetCache();
        RailLinks.ResetCache();
        RailPlans.ResetCache();
        // The old railways' track goes into the graph from the same layout in every world (it lays nothing unless the
        // railways are built, RailNodes.Active)
        Railway.TrackGenerator.Layout = RailTrackLayout.SpansAt;
        TreeGenerator.ResetCaches();
        DistantTrees.ResetCache();
        HellTrees.ResetCache();
        BasaltRuinPlacement.ResetCache();
        DungeonPlacement.ResetCache();
        OutpostShafts.ResetCache();
        CenoteGenerator.ResetCache();
        OasisGenerator.ResetCache();
        BambooGroves.ResetCache();
        MeteorGenerator.ResetCache();
        HotSpringGenerator.ResetCache();
        OilPools.ResetCache();
        SaltFlats.ResetCache();
        MirePits.ResetCache();
        GardenPlacement.ResetCache();
        SkyIslandSites.ResetCache();
        SkyIslandBodies.ResetCache();
        SkyCitadels.ResetCache();
        SkyHomes.ResetCache();
        SkyCloudBatches.ResetCache();
        SkyTrees.ResetCache();
        SkyPonds.ResetCache();
        BalancingStones.ResetCache();
        SkyGrowths.ResetCache();
        TowerPlacement.ResetCache();
        WorldGen.Igloos.IglooSites.ResetCache();
        WorldGen.Coast.Wrecks.ShipwreckSites.ResetCache();
        WorldGen.Ents.EntSites.ResetCache();
        PyramidPlacement.ResetCache();
        WorldGen.Shrines.JungleShrinePlacement.ResetCache();
        WaystonePlacement.ResetCache();
        TerrainPeaks.ResetCaches();
        EarthPillars.ResetCache();
        RockTowers.ResetCache();
        WildMassifs.ResetCache();
        TrailRanges.ResetCache();
        CraggyRanges.ResetCache();
        WorldGen.Alps.AlpineRegions.ResetCache();
        HillOutcrops.ResetCache();
        BigBoulders.ResetCache();
        WheatFields.ResetCache();
        LiftedLand.ResetCache();
        FootShelves.ResetCache();
        WorldGen.Passages.MountainPassages.ResetCache();
        KarstIslets.ResetCache();
        VolcanoSites.ResetCache();
        CaveLavaLakes.ResetCache();
        GreatLakes.ResetCaches();
        WindingLakes.ResetCaches();
        GrandLakes.ResetCaches();
        WaterBodies.ResetCaches();
        WaterfallSites.ResetCaches();
        SpireSites.ResetCache();
        SpireFalls.ResetCache();
        HighRivers.ResetCache();
        WaterSeal.ResetCache();
        MegaArchSites.ResetCache();
        ScorchSinkholes.ResetCache();
        ScorchForms.ResetCache();
        MonolithSites.ResetCache();
        LeaningRockSites.ResetCache();
        DryTowerSites.ResetCache();
        AnomalySites.ResetCache();
        DesertRockSites.ResetCache();
        WorldGen.DesertHollows.DesertHollowSites.ResetCache();
        WorldGen.Prows.CliffProwSites.ResetCache();
    }
}
