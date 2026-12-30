using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Coast.Wrecks;
using VoxelEngine.WorldGen.Dens;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Hell.BasaltRuins;
using VoxelEngine.WorldGen.Igloos;
using VoxelEngine.WorldGen.Ocean;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.Tests.WorldGen.Features;
using Xunit;
using Stage = VoxelEngine.WorldGen.WorldgenStageTimer.Stage;
using VoxelEngine.WorldGen.Structures.Dungeons;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Structures.Citadels;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// The chunk-level feature stamp gates (PERF_TODO G6): <see cref="ChunkTerrainFill.GenerateBlockData"/>
/// skips a stamp whose <see cref="StampBand"/> misses the chunk, which must never change a generated
/// chunk. Three rules lock that down: the gated fill is byte-identical to the ungated one
/// (<c>stampGates: false</c>) over the <see cref="StampGateSample"/> chunks; every stamp, run on the
/// exact input the fill hands it, changes cells only inside its own band; and a band reaches exactly
/// the chunks that hold one of its cells.
///
/// The default run covers the default sample and stays fast. The exhaustive proof (thousands of
/// chunks, and the identity comparison repeated under a second seed) runs with the sample's
/// environment variable set:
/// <c>VOXEL_STAMP_GATES_EXHAUSTIVE=1 dotnet test
/// OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release --filter FullyQualifiedName~StampGateTests</c>.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StampGateTests
{
    // A second world seed for the exhaustive identity pass; any seed other than the default works
    private const int SecondSeed = WorldSeed.Default + 7919;

    private static readonly Lazy<List<Vector3>> DefaultSeedSample = new(() => StampGateSample.Chunks(StampGateSample.Exhaustive));

    public StampGateTests() => TestContent.EnsureLoaded();

    /// <summary>One feature stamp called directly, in the shape every gated stamp fits.</summary>
    private delegate void StampCall(ushort[] blocks, ref byte[]? state, ColumnData column, int x0, int y0, int z0);

    /// <summary>
    /// A gated stamp: the stage it runs in, its band over (own column, neighborhood min and max height), the
    /// direct call, and whether the sample must see it write at least once.
    /// </summary>
    private sealed record Feature(string Name, Stage Stage, Func<ColumnData, (int Min, int Max), StampBand> Band, StampCall Stamp,
        bool MustWrite);

    private static readonly Feature[] Features =
    [
        new("Volcano", Stage.Volcano, (_, _) => VolcanoStamp.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
                VolcanoStamp.Stamp(b, ref s, c, x, y, z), false),
        new("EarthPillars", Stage.EarthPillars, (c, _) => EarthPillarStamp.WriteBand(c),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) => EarthPillarStamp.Stamp(b, ref s, c, x, y, z), false),
        new("OceanFormations", Stage.OceanFormations, (_, _) => OceanFormations.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
                OceanFormations.Stamp(b, s, c, x, y, z), false),
        new("OceanHabitats", Stage.OceanHabitats, (_, _) => OceanHabitats.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled
                    || !OceanHabitatField.HasRelevantOcean(c)) return;
                OceanSediment.Stamp(b, s, c, x, y, z);
                var field = OceanHabitatField.ReadGeneratedCorners(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
                OceanHabitats.Stamp(b, s, c, x, y, z, field);
                OceanFormationCaps.Stamp(b, s, c, x, y, z, field);
                OceanFlora.Stamp(b, s, c, x, y, z);
            }, false),
        new("CoastFeatures", Stage.CoastFeatures, (_, _) => CoastFeatures.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
                CoastFeatures.Stamp(b, s, c, x, y, z), false),
        new(BambooFeature, Stage.Bamboo, (c, _) => BambooStamp.WriteBand(c),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) => BambooStamp.Stamp(b, ref s, c, x, y, z), false),
        new("Trees", Stage.Trees, (_, nb) => TreeGenerator.WriteBand(nb.Min, nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => TreeGenerator.Stamp(b, ref s, x, y, z), true),
        new("FallenLogs", Stage.FallenLogs, (_, nb) => FallenLogGenerator.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => FallenLogGenerator.Stamp(b, ref s, x, y, z), true),
        new("Boulders", Stage.Boulders, (_, nb) => BoulderGenerator.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => BoulderGenerator.Stamp(b, x, y, z), true),
        new("HillOutcrops", Stage.HillOutcrops, (c, nb) => HillOutcropStamp.WriteBand(c, nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => HillOutcropStamp.Stamp(b, s, x, y, z), false),
        new("BigBoulders", Stage.BigBoulders, (c, nb) => BigBoulderStamp.WriteBand(c, nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => BigBoulderStamp.Stamp(b, s, x, y, z), false),
        new("Cairns", Stage.Cairns, (c, _) => CairnGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => CairnGenerator.Stamp(b, x, y, z), false),
        new("RuinedPillars", Stage.RuinedPillars, (c, _) => RuinedPillarGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => RuinedPillarGenerator.Stamp(b, x, y, z), false),
        new("DesertWells", Stage.DesertWells, (_, nb) => DesertWellGenerator.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => DesertWellGenerator.Stamp(b, x, y, z), false),
        new("DesertSkeletons", Stage.DesertSkeletons, (_, nb) => DesertSkeletons.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => DesertSkeletons.Stamp(b, x, y, z), false),
        new("RuinsSurface", Stage.RuinsSurface, (_, nb) => RuinPlacement.SurfaceBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => RuinPlacement.StampSurface(b, ref s, x, y, z), false),
        new("SpiderDens", Stage.SpiderDens, (_, nb) => SpiderDenStamp.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) => SpiderDenStamp.Stamp(b, ref s, c, x, y, z), false),
        new("UnderJungle", Stage.UnderJungle, (_, _) => UnderJungleStamp.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) =>
            {
                if (UnderJungleLand.Active) UnderJungleStamp.Stamp(b, ref s, x, y, z);
            }, false),
        new("Outposts", Stage.Outposts, (_, nb) => OutpostStamp.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile == WorldGenProfile.Dynamic) OutpostStamp.Stamp(b, ref s, c, x, y, z, stampGates: false);
            }, false),
        new("RuinsUnderground", Stage.RuinsUnderground, (_, nb) => RuinPlacement.UndergroundBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => RuinPlacement.StampUnderground(b, ref s, x, y, z), false),
        new("WaystonesSurface", Stage.WaystonesSurface, (_, nb) => WaystonePlacement.SurfaceBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => WaystonePlacement.StampSurface(b, ref s, x, y, z), false),
        new("Dungeons", Stage.Dungeons, (_, nb) => DungeonPlacement.WriteBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => DungeonPlacement.Stamp(b, ref s, x, y, z), false),
        new("WaystonesUnderground", Stage.WaystonesUnderground, (_, nb) => WaystonePlacement.UndergroundBand(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => WaystonePlacement.StampUnderground(b, ref s, x, y, z), false),
        new("Geodes", Stage.Geodes, (_, _) => GeodeGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => GeodeGenerator.Stamp(b, x, y, z), true),
        new("Meteors", Stage.Meteors, (c, _) => MeteorGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => MeteorGenerator.Stamp(b, c, x, y, z), true),
        new("Cenotes", Stage.Cenotes, (c, _) => CenoteGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => CenoteGenerator.Stamp(b, ref s, x, y, z), false),
        new("Reeds", Stage.Reeds, (c, _) => ReedGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => ReedGenerator.Stamp(b, c, x, y, z), false),
        new("LilyPads", Stage.LilyPads, (c, _) => LilyPadGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => LilyPadGenerator.Stamp(b, c, x, y, z), false),
        new("GlowMushrooms", Stage.GlowMushrooms, (c, _) => GlowMushroomGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => GlowMushroomGenerator.Stamp(b, c, x, y, z), false),
        new("CaveFormations", Stage.CaveFormations, (c, _) => CaveFormationGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => CaveFormationGenerator.Stamp(b, c, x, y, z), true),
        new("UndergroundPools", Stage.UndergroundPools, (c, _) => UndergroundPoolGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => UndergroundPoolGenerator.Stamp(b, c, x, y, z), false),
        new("JungleShafts", Stage.JungleShafts, (c, _) => JungleShafts.WriteBand(c),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile == WorldGenProfile.Dynamic) JungleShafts.Stamp(b, ref s, c, x, y, z);
            }, false),
        new(SeaCliffsFeature, Stage.SeaCliffs, (c, _) => SeaCliffCarver.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile == WorldGenProfile.Dynamic) SeaCliffCarver.Stamp(b, c, x, y, z);
            }, false),
        new("CaveBiomes", Stage.CaveBiomes, (c, _) => CaveBiomes.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => CaveBiomes.Stamp(b, c, x, y, z), true),
        new("BiomeStone", Stage.CaveBiomes, (c, _) => BiomeStone.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => BiomeStone.Stamp(b, c, x, y, z), true),
        new("CaveDressing", Stage.CaveDressing, (c, _) => CaveDressing.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile == WorldGenProfile.Dynamic) CaveDressing.Stamp(b, c, x, y, z);
            }, false),
        new("CaveOres", Stage.CaveOres, (_, _) => CaveOres.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) =>
            {
                var map = new CaveBiomeMap();
                if (CaveBiomes.Fill(map, c, x, y, z)) CaveOres.Stamp(b, map, x, y, z);
            }, true),
        new("IceSpikes", Stage.IceSpikes, (c, nb) => IceSpikeGenerator.WriteBand(c, nb.Max),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => IceSpikeGenerator.Stamp(b, c, x, y, z), false),
        new("SnowGround", Stage.Snow, (c, _) => SnowGenerator.GroundWriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => SnowGenerator.StampGround(b, c, x, y, z), true),
        new("Pebbles", Stage.Pebbles, (c, _) => PebbleGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => PebbleGenerator.Stamp(b, c, x, y, z), true),
        new("Sticks", Stage.Sticks, (c, _) => StickGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) => StickGenerator.Stamp(b, ref s, c, x, y, z), false),
        new("Cotton", Stage.Cotton, (c, _) => CottonGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => CottonGenerator.Stamp(b, c, x, y, z), false),
        new("WildCrops", Stage.WildCrops, (c, _) => WildCropGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile == WorldGenProfile.Dynamic) WildCropGenerator.Stamp(b, c, x, y, z);
            }, false),
        new("WheatFields", Stage.WheatFields, (c, _) => WheatFields.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => WheatFields.Stamp(b, c, x, y, z), false),
        new("DesertFlora", Stage.DesertFlora, (c, _) => DesertFloraGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => DesertFloraGenerator.Stamp(b, c, x, y, z), false),
        new("JungleBushes", Stage.JungleBushes, (c, _) => JungleBushGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => JungleBushGenerator.Stamp(b, c, x, y, z), false),
        new("Flowers", Stage.Flowers, (c, _) => FlowerGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => FlowerGenerator.Stamp(b, c, x, y, z), true),
        new("Foliage", Stage.Foliage, (c, _) => FoliageGenerator.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => FoliageGenerator.Stamp(b, c, x, y, z), true),
        new("Oasis", Stage.Oasis, (c, _) => OasisFlora.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => OasisFlora.Stamp(b, c, x, y, z), false),
        new("CliffVines", Stage.CliffVines, (c, nb) => CliffVineGenerator.WriteBand(c, nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) =>
            {
                if (WorldSeed.Profile == WorldGenProfile.Dynamic) CliffVineGenerator.Stamp(b, ref s, c, x, y, z);
            }, false),
        new("Towers", Stage.Towers, (_, nb) => TowerPlacement.Band(nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => TowerPlacement.Stamp(b, ref s, x, y, z), true),
        new("Igloos", Stage.Igloos, (_, nb) => IglooSites.Band(nb.Min, nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => IglooSites.Stamp(b, ref s, x, y, z), false),
        new("BeachProps", Stage.BeachProps, (c, _) => BeachProps.WriteBand(c),
            (ushort[] b, ref byte[]? s, ColumnData c, int x, int y, int z) => BeachProps.Stamp(b, ref s, c, x, y, z), false),
        new("RiverCountry", Stage.RiverCountry, (c, _) => RiverCountryFlora.WriteBand(c),
            (ushort[] b, ref byte[]? _, ColumnData c, int x, int y, int z) => RiverCountryFlora.Stamp(b, c, x, y, z), false),
        new("Shipwrecks", Stage.Shipwrecks, (_, nb) => ShipwreckSites.Band(nb.Min, nb.Max),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => ShipwreckSites.Stamp(b, ref s, x, y, z), false),
        new("Clouds", Stage.Clouds, (_, _) => CloudPatchGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => CloudPatchGenerator.Stamp(b, x, y, z), true),
        new("CloudSea", Stage.CloudSea, (_, _) => CloudSeaGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => CloudSeaGenerator.Stamp(b, x, y, z), true),
        new("SkyIslands", Stage.SkyIslands, (_, _) => SkyIslandGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => SkyIslandGenerator.Stamp(b, x, y, z), true),
        new("RuinsSky", Stage.RuinsSky, (_, _) => RuinPlacement.SkyBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => RuinPlacement.StampSky(b, ref s, x, y, z), false),
        new("CloudBatches", Stage.CloudBatches, (_, _) => SkyCloudBatches.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => SkyCloudBatches.Stamp(b, x, y, z), false),
        new("Citadels", Stage.Citadels, (_, _) => RuinPlacement.SkyBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => SkyCitadels.Stamp(b, ref s, x, y, z), false),
        new("Gardens", Stage.Gardens, (_, _) => SkyIslandGenerator.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => GardenPlacement.Stamp(b, ref s, x, y, z), false),
        new("Homes", Stage.Homes, (_, _) => SkyHomes.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => SkyHomes.Stamp(b, ref s, x, y, z), false),
        new("WaystonesSky", Stage.WaystonesSky, (_, _) => WaystonePlacement.SkyBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => WaystonePlacement.StampSky(b, ref s, x, y, z), false),
        new("Barrier", Stage.Barrier, (_, _) => BarrierGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => BarrierGenerator.Stamp(b, x, y, z), true),
        new("RuinsHell", Stage.RuinsHell, (_, _) => HellGenerator.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => RuinPlacement.StampHell(b, ref s, x, y, z), false),
        new("WaystonesHell", Stage.WaystonesHell, (_, _) => HellGenerator.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => WaystonePlacement.StampHell(b, ref s, x, y, z), false),
        new("RuinsBasalt", Stage.RuinsBasalt, (_, _) => HellGenerator.WriteBand(),
            (ushort[] b, ref byte[]? s, ColumnData _, int x, int y, int z) => BasaltRuinPlacement.Stamp(b, ref s, x, y, z), false),
        new("Hell", Stage.Hell, (_, _) => HellGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => HellGenerator.Stamp(b, x, y, z), true),
        new("Vulcanite", Stage.Vulcanite, (_, _) => VulcaniteGenerator.WriteBand(),
            (ushort[] b, ref byte[]? _, ColumnData _, int x, int y, int z) => VulcaniteGenerator.Stamp(b, x, y, z), false),
    ];

    private static Chunk Generate(Vector3 pos, WorldgenStageTimer? timer, bool stampGates)
    {
        var chunk = new Chunk(null!, pos, generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk, timer, stampGates);
        return chunk;
    }

    private static bool SameOrBothNull<T>(T[]? a, T[]? b) =>
        a is null ? b is null : b is not null && a.SequenceEqual(b);

    [Fact]
    public void TheGatedFillIsByteIdenticalToTheUngatedFill()
    {
        var rejected = new bool[Features.Length];
        var admitted = new bool[Features.Length];

        CompareGatedWithUngated(DefaultSeedSample.Value, rejected, admitted);

        if (StampGateSample.Exhaustive)
        {
            try
            {
                WorldSeed.Apply(SecondSeed);
                CompareGatedWithUngated(StampGateSample.Chunks(exhaustive: true), rejected, admitted);
            }
            finally
            {
                WorldSeed.Apply(WorldSeed.Default);
            }
        }

        // Otherwise the comparison proves nothing about that gate: it must both skip and run
        for (var f = 0; f < Features.Length; f++)
        {
            Assert.True(rejected[f], $"{Features[f].Name}: its gate never skipped a filled sample chunk");
            // Hell's top is a chunk edge, so no filled (overworld-pipeline) chunk reaches hell's band: the
            // hell stamps run only on the wholly-hell path, which the byte comparison above already covers
            var hellOnly = Features[f].Name.EndsWith("Hell") && (WorldGenerationConfig.HellTopY + 1) % Chunk.Size == 0;
            if (hellOnly) continue;
            // The sea cliffs exist only in a Dynamic world, whose cliff sites DynamicSeaCliffGateMatchesTheUngatedFill samples
            // and the bamboo groves too, which DynamicBambooGateMatchesTheUngatedFill samples
            if (Features[f].Name is SeaCliffsFeature or BambooFeature) continue;
            Assert.True(admitted[f], $"{Features[f].Name}: its gate never admitted a filled sample chunk");
        }
    }

    [Fact]
    public void DynamicGroundCoverGatesMatchUngatedFixedForestAndJungleColumns()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var positions = new List<Vector3> { new(0, 2, 0), new(27, 2, 51) };
            CompareGatedWithUngated(positions, new bool[Features.Length], new bool[Features.Length]);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private const string SeaCliffsFeature = "SeaCliffs";
    private const string BambooFeature = "Bamboo";

    [Fact]
    public void DynamicBambooGateMatchesTheUngatedFill()
    {
        try
        {
            WorldSeed.Apply(BambooGroveTests.NearbySeed, WorldGenProfile.Dynamic);
            // The chunk stacks through the grove's middle and across its rim, from under its floor to over its crowns
            var site = BambooGroveTests.Nearest();
            var ground = (int)TerrainGenerator.LandHeightAt(site.X, site.Z) >> Chunk.SizeShift;
            var positions = new List<Vector3>();
            foreach (var x in (int[])[site.X, site.X + (int)site.Radius])
                for (var cy = ground - 2; cy <= ground + 2; cy++)
                    positions.Add(new Vector3(x >> Chunk.SizeShift, cy, site.Z >> Chunk.SizeShift));

            var rejected = new bool[Features.Length];
            var admitted = new bool[Features.Length];
            CompareGatedWithUngated(positions, rejected, admitted);
            var f = Array.FindIndex(Features, feature => feature.Name == BambooFeature);
            Assert.True(rejected[f] && admitted[f], "the bamboo gate must both skip and run");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void DynamicSeaCliffGateMatchesTheUngatedFill()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            // The chunk stacks through the nearest cliff site of each kind, from under the rock repaint to over the top
            var positions = new List<Vector3>();
            var kinds = new HashSet<SeaCliffSiteKind>();
            for (var g = 0; g <= 40 && kinds.Count < 4; g++)
            for (var gx = -g; gx <= g; gx++)
            for (var gz = -g; gz <= g; gz++)
            {
                if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != g) continue;
                var site = SeaCliffSites.SiteAt(gx, gz);
                if (!site.Exists || !kinds.Add(site.Kind)) continue;
                int cx = (int)MathF.Floor(site.X) >> Chunk.SizeShift, cz = (int)MathF.Floor(site.Z) >> Chunk.SizeShift;
                for (var cy = -3; cy <= 3; cy++) positions.Add(new Vector3(cx, cy, cz));
            }

            var rejected = new bool[Features.Length];
            var admitted = new bool[Features.Length];
            CompareGatedWithUngated(positions, rejected, admitted);
            var f = Array.FindIndex(Features, feature => feature.Name == SeaCliffsFeature);
            Assert.True(rejected[f] && admitted[f], "the sea cliff gate must both skip and run");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static void CompareGatedWithUngated(List<Vector3> positions, bool[] rejected, bool[] admitted)
    {
        var timer = new WorldgenStageTimer();
        foreach (var pos in positions)
        {
            timer.Clear();
            var gated = Generate(pos, timer, stampGates: true);
            var ungated = Generate(pos, null, stampGates: false);

            Assert.True(gated.Storage.ToDense().SequenceEqual(ungated.Storage.ToDense()), $"blocks differ at {pos}");
            Assert.True(SameOrBothNull(gated.StateArray, ungated.StateArray), $"state differs at {pos}");
            Assert.True(gated.SolidCount == ungated.SolidCount, $"solid count differs at {pos}");
            Assert.True(gated.SurfaceMinY == ungated.SurfaceMinY, $"surface min y differs at {pos}");
            Assert.True(gated.IsBlockDataReady == ungated.IsBlockDataReady, $"readiness differs at {pos}");
            Assert.True(SameOrBothNull(gated.FluidFrontier, ungated.FluidFrontier), $"fluid frontier differs at {pos}");

            // Only a filled chunk, or a sky chunk in a sky layer's band (whose short path runs only the
            // sky stamps), ever reaches the stamps, so only those say anything about a gate
            if (timer.MarksOf(Stage.Fill) == 0 && timer.MarksOf(Stage.Clouds) == 0) continue;

            var column = ColumnCache.Get((int)pos.X, (int)pos.Z);
            var neighborhood = ChunkTerrainFill.NeighborhoodHeights((int)pos.X, (int)pos.Z);
            for (var f = 0; f < Features.Length; f++)
            {
                if (Features[f].Band(column, neighborhood).Reaches(gated.LowerBoundY))
                    admitted[f] = true;
                else
                    rejected[f] = true;
            }
        }
    }

    [Fact]
    public void EveryStampWritesOnlyInsideItsWriteBand()
    {
        var wrote = new bool[Features.Length];
        var snapshots = new Dictionary<Stage, (ushort[] Blocks, byte[]? State)>();
        Chunk? current = null;
        var timer = new WorldgenStageTimer
        {
            AfterMark = s => snapshots[s] = ((ushort[])ChunkBlocks.DenseScratch.Clone(), Clone(current!.StateArray)),
        };

        foreach (var pos in DefaultSeedSample.Value)
        {
            snapshots.Clear();
            current = new Chunk(null!, pos, generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(current, timer, stampGates: false);
            if (!snapshots.ContainsKey(Stage.Fill)) continue;

            var cx = (int)pos.X;
            var cz = (int)pos.Z;
            var column = ColumnCache.Get(cx, cz);
            var neighborhood = ChunkTerrainFill.NeighborhoodHeights(cx, cz);
            var x0 = cx * Chunk.Size;
            var y0 = current.LowerBoundY;
            var z0 = cz * Chunk.Size;

            for (var f = 0; f < Features.Length; f++)
            {
                var feature = Features[f];
                var (inBlocks, inState) = snapshots[feature.Stage - 1];
                var blocks = (ushort[])inBlocks.Clone();
                var state = Clone(inState);
                feature.Stamp(blocks, ref state, column, x0, y0, z0);

                var band = feature.Band(column, neighborhood);
                for (var i = 0; i < blocks.Length; i++)
                {
                    if (blocks[i] == inBlocks[i] && StateAt(state, i) == StateAt(inState, i)) continue;

                    wrote[f] = true;
                    var ly = (i >> Chunk.SizeShift) & Chunk.SizeMask;
                    Assert.True(band.Contains(y0 + ly),
                        $"{feature.Name} wrote cell {i} (world y {y0 + ly}) of chunk {pos} outside its band [{band.Min}, {band.Max}]");
                }
            }
        }

        // A stamp that never writes across the sample proves nothing about its band
        for (var f = 0; f < Features.Length; f++)
            if (Features[f].MustWrite)
                Assert.True(wrote[f], $"{Features[f].Name} never wrote a cell across the sample");
    }

    private static byte[]? Clone(byte[]? array) => (byte[]?)array?.Clone();

    private static byte StateAt(byte[]? state, int i) => state is null ? (byte)0 : state[i];

    [Fact]
    public void ABandReachesExactlyTheChunksThatHoldOneOfItsCells()
    {
        var state = 0x5EED_6A7EUL;
        var sawReach = false;
        var sawMiss = false;

        for (var n = 0; n < 20000; n++)
        {
            var worldY0 = ((int)(Next(ref state) % 512) - 256) * Chunk.Size;
            var band = DrawBand(ref state, worldY0);

            var holdsCell = false;
            for (var y = worldY0; y < worldY0 + Chunk.Size; y++)
                holdsCell |= band.Contains(y);

            Assert.True(band.Reaches(worldY0) == holdsCell,
                $"band [{band.Min}, {band.Max}] at chunk floor {worldY0}: Reaches {band.Reaches(worldY0)}, holds a cell {holdsCell}");
            Assert.True(StampBand.Everywhere.Reaches(worldY0), $"the everywhere band misses chunk floor {worldY0}");
            sawReach |= holdsCell;
            sawMiss |= !holdsCell;
        }

        Assert.True(sawReach && sawMiss, "the draw never produced both a reaching and a missing band");
    }

    /// <summary>
    /// A band around a chunk floor: mostly near it (so the floor and ceiling edges are hit often),
    /// sometimes empty, sometimes open below at int.MinValue or open above at int.MaxValue.
    /// </summary>
    private static StampBand DrawBand(ref ulong state, int worldY0)
    {
        var min = worldY0 + (int)(Next(ref state) % 48) - 24;
        var max = min + (int)(Next(ref state) % 40) - 8;
        switch (Next(ref state) % 6)
        {
            case 0:
                min = int.MinValue;
                break;
            case 1:
                max = int.MaxValue;
                break;
            case 2:
                (min, max) = (max, min);
                break;
        }

        return new StampBand(min, max);
    }

    private static ulong Next(ref ulong state) => SplitMix64.Mix(state += 0x9E3779B97F4A7C15UL);
}
