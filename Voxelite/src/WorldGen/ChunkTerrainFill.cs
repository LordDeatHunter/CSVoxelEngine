using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Alps;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Chambers;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Coast.Wrecks;
using VoxelEngine.WorldGen.Dens;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Fossils;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Hell.BasaltRuins;
using VoxelEngine.WorldGen.Igloos;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Ocean;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.RailTunnels;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Ground;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water;
using static VoxelEngine.Chunks.Chunk;
using Stage = VoxelEngine.WorldGen.WorldgenStageTimer.Stage;
using VoxelEngine.WorldGen.Structures.Dungeons;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Structures.Citadels;
using VoxelEngine.WorldGen.UnderJungle;
using VoxelEngine.WorldGen.Wetlands;

namespace VoxelEngine.WorldGen;

/// <summary>The worldgen fill of a fresh <see cref="Chunk"/>: column fill, carvers, water, mud, lava and every feature stamp, written into the generating thread's dense work array (<see cref="ChunkBlocks.DenseScratch"/>) and handed to the chunk at the end, never through the edit API, so a generated chunk is neither marked modified nor journaled. A pure function of world position; runs on the generation workers.</summary>
internal static class ChunkTerrainFill
{
    /// <summary>Each generation worker's cave biome map, reused chunk after chunk (CaveBiomes.Fill writes every cell).</summary>
    [ThreadStatic] private static CaveBiomeMap? t_caveMap;

    // The chamber caves' keep mask: one bit a cell
    private const int KeepWords = BlockCount / 64;
    [ThreadStatic] private static ulong[]? t_keep;

    // The dense work array of a lake planner's query, which runs inside another chunk's fill and never inside its own kind
    [ThreadStatic] private static ushort[]? t_probeBlocks;

    /// <summary>
    /// Fills the terrain columns (grass / dirt / stone by depth), lets the cave carvers clear
    /// their air out of the result, floods everything below sea level, then stamps trees onto
    /// the surface. Runs on a generation worker thread. A <see cref="WorldgenStageTimer"/>, passed
    /// only by the tests and the worldgen cost probe (null in production), is charged each stage's
    /// wall time without changing the output. <paramref name="stampGates"/> is a test seam:
    /// false runs every feature stamp whatever its <see cref="StampBand"/>, exactly as before the
    /// gates existed, so a test can prove the gated fill identical; production never passes it.
    /// <paramref name="generateLakes"/> is false only for the lake planner's pure terrain queries;
    /// those queries own scratch/maps, omit cave life that the lake would displace, and skip statistics.
    /// </summary>
    internal static void GenerateBlockData(Chunk chunk, WorldgenStageTimer? timer = null, bool stampGates = true, bool generateLakes = true)
    {
        // Worldgen timing for the X/VOXEL_DEBUG console line (WorldgenStats, the `wgen` token)
        var genStart = System.Diagnostics.Stopwatch.GetTimestamp();
        timer?.Begin(genStart);
        // The stamps write a dense id array that used to arrive zeroed with the chunk; the scratch is reused
        var blocks = generateLakes ? ChunkBlocks.DenseScratch : t_probeBlocks ??= new ushort[BlockCount];
        Array.Clear(blocks);
        var column = ColumnCache.Get((int)chunk.Position.X, (int)chunk.Position.Z);
        var lowerBoundY = chunk.LowerBoundY;
        chunk.SurfaceMinY = column.LowestSurfaceY;

        // Wholly in hell: every cell is the hell generator's, which writes all of them, so nothing
        // the overworld pipeline would put here first survives. Skipping it is bit-identical (the
        // ungated test path, stampGates false, runs it all and proves that) and spares a hell chunk
        // the neighborhood scan, the carvers and every stamp.
        if (stampGates && WorldGenerationConfig.HellEnabled && HellGenerator.Covers(lowerBoundY))
        {
            timer?.Mark(Stage.Columns);
            HellGenerator.Stamp(blocks, (int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size);
            timer?.Mark(Stage.Hell);
            StampVulcanite(blocks, (int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size, stampGates);
            timer?.Mark(Stage.Vulcanite);
            StampHellTrees(chunk, blocks, (int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size);
            timer?.Mark(Stage.HellTrees);
            StampHellFormations(blocks, column, (int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size,
                stampGates, generateLakes);
            timer?.Mark(Stage.HellFormations);
            StampHellRuins(chunk, blocks, (int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size, stampGates, timer);
            StampFormationRocks(blocks, generateLakes);
            timer?.Mark(Stage.FormationRocks);
            Finish(chunk, blocks, column, lowerBoundY, timer, genStart, generateLakes);
            return;
        }

        // Entirely above the terrain: nothing to fill, nothing to carve, nothing to stamp.
        // With trees enabled the band above the surface still needs generation (a tree reaches
        // TreeGenerator.ReachUp above its base), and overhanging limbs near cliffs can cross
        // from higher neighboring columns, so the test uses the tallest column in reach. The
        // same neighborhood maximum bounds the scenery whose site may sit in a neighbor column.
        var (neighborhoodMinHeight, neighborhoodMaxHeight) = NeighborhoodHeights((int)chunk.Position.X, (int)chunk.Position.Z);
        var maxHeight = column.MaxHeight;
        if (WorldGenerationConfig.TreesEnabled)
            maxHeight = neighborhoodMaxHeight + TreeGenerator.ReachUp + 1;
        // A battle tower rises up to TowerPlacement.MaxHeightAboveGround over its ground, far past a
        // tree's reach. Only a chunk column a tower's footprint reaches pays it (the rest pay a few
        // hash and box rejects), and it keeps a tower chunk out of both the empty early-out and the
        // sky short path, so the full pipeline below stamps it.
        if (WorldGenerationConfig.TowersEnabled)
            maxHeight = Math.Max(maxHeight,
                TowerPlacement.TopReaching((int)chunk.Position.X * Size, (int)chunk.Position.Z * Size));
        // An igloo's dome stands over ground a treeless, switched-off-trees world would otherwise call empty
        if (IglooConfig.Enabled)
            maxHeight = Math.Max(maxHeight,
                IglooSites.TopReaching((int)chunk.Position.X * Size, (int)chunk.Position.Z * Size));

        if (ShipwreckConfig.Enabled)
            maxHeight = Math.Max(maxHeight,
                ShipwreckSites.TopReaching((int)chunk.Position.X * Size, (int)chunk.Position.Z * Size));
        maxHeight = Math.Max(maxHeight,
            JungleShrinePlacement.TopReaching((int)chunk.Position.X * Size, (int)chunk.Position.Z * Size));

        // A chunk above the terrain still has water to fill when a body's surface reaches into it:
        // the sea reaches sea level, a lake its own level. A column that holds no water reports
        // NoWater, which no y is at or below.
        var needsWater = WorldGenerationConfig.WaterEnabled
                         && lowerBoundY <= column.MaxWaterLevel;
        timer?.Mark(Stage.Columns);
        if (lowerBoundY > maxHeight + 1 && !needsWater)
        {
            // A sky chunk is all air but for the sky layers (the cloud patches, the cloud sea and
            // the sky islands). With the gates on it takes just their stamps; the ungated test path
            // runs the whole pipeline instead, which writes nothing else up here, and so proves the
            // short path identical. A chunk outside every sky band stays empty and skips meshing.
            if (!InSkyLayers(lowerBoundY))
            {
                chunk.IsBlockDataReady = true;
                if (generateLakes) WorldgenStats.AddChunk(System.Diagnostics.Stopwatch.GetTimestamp() - genStart);
                return;
            }

            if (stampGates)
            {
                StampSky(chunk, blocks, (int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size,
                    stampGates, timer);
                Finish(chunk, blocks, column, lowerBoundY, timer, genStart, generateLakes);
                return;
            }
        }

        // An outpost's plan reads finished terrain through a probe, which generates chunks of its own (never with
        // outposts, so it cannot recurse): the sites in reach are built now, before this chunk's own fill starts.
        // Dynamic only, so a Legacy world keeps generating exactly what it did
        var outposts = generateLakes && OutpostConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;
        if (outposts) OutpostSites.Prepare((int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size, stampGates);
        // The railways' trestle plans read finished terrain the same way, built before the fill as well
        var railways = generateLakes && RailNodes.Active;
        if (railways) RailPlans.Prepare((int)chunk.Position.X * Size, lowerBoundY, (int)chunk.Position.Z * Size);

        for (var x = 0; x < Size; x++)
        {
            for (var z = 0; z < Size; z++)
            {
                var i = (x << SizeShift) | z;
                ColumnCache.GenerateColumn(blocks, (int)chunk.Position.X, (int)chunk.Position.Z, x, z, column.Heights[i], column.Bed[i], column.DirtDepth[i],
                    lowerBoundY, column.GroundBiome(i), column);
            }
        }
        timer?.Mark(Stage.Fill);

        var worldX0 = (int)chunk.Position.X * Size;
        var worldZ0 = (int)chunk.Position.Z * Size;

        // The cave biome of every cell, classified once (a pure function of position and the column, never
        // of the blocks) and read by the cave shape, the ore richness and the palette pass below. Null when
        // every cell is plain, which every consumer treats exactly as before the cave biomes existed.
        CaveBiomeMap? caves = null;
        if (WorldGenerationConfig.CaveBiomesEnabled && Admits(stampGates, CaveBiomes.WriteBand(column), lowerBoundY))
        {
            var map = generateLakes ? t_caveMap ??= new CaveBiomeMap() : new CaveBiomeMap();
            if (CaveBiomes.Fill(map, column, worldX0, lowerBoundY, worldZ0)) caves = map;
        }
        timer?.Mark(Stage.CaveBiomeMap);

        // Both carvers only ever clear blocks at or below their own column's terrain top:
        // NoiseCaves breaks each column at `depth < 0` before it reads a block or a sample, and
        // WormCarver skips every y at `depth < margin`, margin = WormSurfaceMargin * (1 - EntranceWeight)
        // in [0, 6] (EntranceWeight is a clamped SmoothStep). Both read this chunk's own
        // column.Heights, so a chunk whose tallest column ends below its floor is untouchable by
        // either and skipping them is bit-identical. It saves the 1000-call cave lattice
        // (NoiseCaves.SampleLattice) on every sea chunk the needsWater clause above keeps alive
        // over its own sea floor.
        var carvable = column.MaxHeight >= lowerBoundY;

        // The chamber caves first (Dynamic only): they open their rooms and mark the landform cells they keep, which the
        // noise caves and the worms then leave standing
        ulong[]? keep = null;
        if (carvable && ChamberCaves.Active)
        {
            keep = generateLakes ? t_keep ??= new ulong[KeepWords] : new ulong[KeepWords];
            Array.Clear(keep);
            if (!ChamberCaves.Carve(blocks, column, worldX0, lowerBoundY, worldZ0, keep)) keep = null;
        }
        timer?.Mark(Stage.Chambers);

        if (carvable && WorldGenerationConfig.NoiseCavesEnabled)
            NoiseCaves.Carve(blocks, column, worldX0, lowerBoundY, worldZ0, caves, keep);
        timer?.Mark(Stage.NoiseCaves);

        if (carvable && WorldGenerationConfig.WormCavesEnabled)
            WormCarver.Carve(blocks, column, worldX0, lowerBoundY, worldZ0, keep);
        timer?.Mark(Stage.WormCaves);

        // The jungle's leaf-covered shafts, with the carvers, so the ores rim their walls and the cave palette
        // dresses them like any cave face
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && Admits(stampGates, JungleShafts.WriteBand(column), lowerBoundY))
        {
            var state = chunk.StateArray;
            JungleShafts.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.JungleShafts);

        // The sea cliff coast's lean, grottos, arches and pale rock, after the carvers (so a grotto floods the cave air
        // it meets in its own cells) and before the ores, which then rim its walls like any cave face
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && Admits(stampGates, SeaCliffCarver.WriteBand(column), lowerBoundY))
            SeaCliffCarver.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.SeaCliffs);

        // After the carvers, so veins rim cave walls instead of being eaten by them: malachite, coal, hematite, tin and
        // the layered ores over one shared host scan, each ore's richness following the cave biome map
        OreVeins.Stamp(blocks, worldX0, lowerBoundY, worldZ0, caves, column, timer);

        // The cave biome exclusive ores host plain stone of their own biome, so they sit before the palette pass
        // (Stage.CaveBiomes), which rewrites only exact stone: an ore stamped here survives even in the
        // magma-touched deep's scorched hellrock.
        if (WorldGenerationConfig.CaveOresEnabled && caves is not null
            && Admits(stampGates, CaveOres.WriteBand(), lowerBoundY))
            CaveOres.Stamp(blocks, caves, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.CaveOres);

        // Rock salt in the bare stone at the surface (the deep sea floor, stripped mountain rock): after the carvers,
        // so it never fills a cave, and before the water, which floods the sea over it
        if (WorldGenerationConfig.RockSaltEnabled && lowerBoundY <= column.MaxHeight
            && lowerBoundY + Size > RockSaltGenerator.LowestY(column))
            RockSaltGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.RockSalt);

        // After the carvers (so caves under the sea floor flood) and before the trees and
        // pebbles, which skip submerged columns rather than growing underwater
        if (WorldGenerationConfig.WaterEnabled)
        {
            FillWater(blocks, column, worldX0, lowerBoundY, worldZ0);
            timer?.Mark(Stage.Water);
            StampMud(blocks, column, worldX0, lowerBoundY, worldZ0);
            // A hot spring's water stands on sulfur, the block that keeps it hot
            if (WorldFeatureConfig.HotSpringsEnabled && lowerBoundY <= column.MaxWaterLevel)
                HotSpringGenerator.StampFloor(blocks, column, worldX0, lowerBoundY, worldZ0);
            // A desert oil pool stains its bed and rim with tar
            if (lowerBoundY <= column.MaxHeight + 1 && lowerBoundY + Size > column.MinHeight - 2)
                OilPoolDressing.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
            // A Charred lava lake's bed and banks cool to obsidian
            if (lowerBoundY <= column.MaxHeight && lowerBoundY + Size > column.MinHeight)
                LavaPoolCrust.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        }
        // A desert salt flat's pan and its crusts, before the flora, which keeps to the sand
        SaltFlats.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        // Quicksand and deep mud, in ground no carver opens any more; nothing below plants or lays anything on them
        MirePits.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Mud);

        // After the sea: flooded cells are water, not air, so only dry cave floors pond lava
        if (WorldGenerationConfig.LavaEnabled)
        {
            LavaGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        }
        timer?.Mark(Stage.Lava);

        // The scorchlands' sulfur crusts and mounds, over the finished ground and by its lava; Dynamic only
        if (MineralConfig.SulfurEnabled && WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, SulfurDeposits.ScorchWriteBand(column), lowerBoundY))
            SulfurDeposits.StampScorch(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Sulfur);

        // A bamboo grove's litter and culms, before the trees, so a crown at its edge keeps out of them
        if (Admits(stampGates, BambooStamp.WriteBand(column), lowerBoundY))
        {
            var state = chunk.StateArray;
            BambooStamp.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Bamboo);

        // Every species (cacti included) stamps here, wood and leaves with their state bytes.
        // Through a local: a ref to the volatile field is refused, and nothing else can see the
        // chunk until IsBlockDataReady flips below.
        // Gated so a chunk deep under its neighborhood's lowest ground never asks for the tree batches round it
        var treeStart = System.Diagnostics.Stopwatch.GetTimestamp();
        if (WorldGenerationConfig.TreesEnabled
            && Admits(stampGates, TreeGenerator.WriteBand(neighborhoodMinHeight, neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            TreeGenerator.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        if (generateLakes) WorldgenStats.AddTreeTicks(System.Diagnostics.Stopwatch.GetTimestamp() - treeStart);
        timer?.Mark(Stage.Trees);

        // Scenery on the floor, after the trees so it never displaces one and into air only.
        // A log's, boulder's or well's site may sit in a neighbor column, so their bands take
        // only an upper bound, from the neighborhood maximum.
        if (WorldFeatureConfig.FallenLogsEnabled
            && Admits(stampGates, FallenLogGenerator.WriteBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            FallenLogGenerator.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.FallenLogs);

        if (WorldFeatureConfig.BouldersEnabled
            && Admits(stampGates, BoulderGenerator.WriteBand(neighborhoodMaxHeight), lowerBoundY))
            BoulderGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Boulders);

        // A landmark on a summit, after everything else so its stack owns the peak
        if (WorldFeatureConfig.CairnsEnabled && Admits(stampGates, CairnGenerator.WriteBand(column), lowerBoundY))
            CairnGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Cairns);

        // Ruins on the dry land, clipped at chunk borders
        if (WorldFeatureConfig.RuinedPillarsEnabled
            && Admits(stampGates, RuinedPillarGenerator.WriteBand(column), lowerBoundY))
            RuinedPillarGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.RuinedPillars);

        if (WorldFeatureConfig.DesertWellsEnabled
            && Admits(stampGates, DesertWellGenerator.WriteBand(neighborhoodMaxHeight), lowerBoundY))
            DesertWellGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.DesertWells);

        // Bleached skeletons on the dead desert sand, clipped at chunk borders
        if (WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, DesertSkeletons.WriteBand(neighborhoodMaxHeight), lowerBoundY))
            DesertSkeletons.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.DesertSkeletons);

        // A dinosaur's skull in the foot of some of the desert's rocks; those of the underground jungle come with its ground
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && Admits(stampGates, FossilSites.DesertBand(neighborhoodMaxHeight), lowerBoundY))
            FossilSites.StampDesert(blocks, chunk.StateArray, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Fossils);

        // Template ruins: after the wells so a ruin owns its footprint, before the deep features and the snow
        if (WorldFeatureConfig.RuinsEnabled
            && Admits(stampGates, RuinPlacement.SurfaceBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            RuinPlacement.StampSurface(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.RuinsSurface);

        // A ruin's waystone a short walk off, right after the ruins so it never hides under one's footprint
        if (WaystonesEnabled && Admits(stampGates, WaystonePlacement.SurfaceBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            WaystonePlacement.StampSurface(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.WaystonesSurface);

        // Deep rock features, after the carvers so a geode's heart is not carved again
        if (WorldFeatureConfig.GeodesEnabled && Admits(stampGates, GeodeGenerator.WriteBand(), lowerBoundY))
            GeodeGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Geodes);

        if (WorldFeatureConfig.MeteorsEnabled && Admits(stampGates, MeteorGenerator.WriteBand(column), lowerBoundY))
            MeteorGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Meteors);

        if (Admits(stampGates, CenoteGenerator.WriteBand(column), lowerBoundY))
        {
            var state = chunk.StateArray;
            CenoteGenerator.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Cenotes);

        // Pond plants, after the water: reeds may replace the shallow cell they stand in, and a
        // lily pad floats on the cell above a lake's top water cell
        if (WorldFeatureConfig.ReedsEnabled && Admits(stampGates, ReedGenerator.WriteBand(column), lowerBoundY))
            ReedGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Reeds);

        if (WorldFeatureConfig.LilyPadsEnabled && Admits(stampGates, LilyPadGenerator.WriteBand(column), lowerBoundY))
            LilyPadGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.LilyPads);

        // The wetlands' flora, after the trees (a mangrove's root tangle reads its wood) and the plain pads and reeds
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && Admits(stampGates, WetlandFlora.WriteBand(column), lowerBoundY))
            WetlandFlora.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Wetlands);

        // Cave life, after the carvers and the water: only carved, dry air takes any
        if (generateLakes && WorldFeatureConfig.GlowMushroomsEnabled
            && Admits(stampGates, GlowMushroomGenerator.WriteBand(column), lowerBoundY))
            GlowMushroomGenerator.Stamp(blocks, column, caves, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.GlowMushrooms);

        if (generateLakes && WorldFeatureConfig.CaveFormationsEnabled
            && Admits(stampGates, CaveFormationGenerator.WriteBand(column), lowerBoundY))
            CaveFormationGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.CaveFormations);

        // Loose rock buried inside stone, after the carvers so a pocket never fills a cave
        if (WorldFeatureConfig.GravelPocketsEnabled)
            GravelPocketGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.GravelPockets);

        // Underground water, after the lava so a pool never sits in a lava cell
        if (WorldFeatureConfig.UndergroundPoolsEnabled
            && Admits(stampGates, UndergroundPoolGenerator.WriteBand(column), lowerBoundY))
            UndergroundPoolGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.UndergroundPools);

        // The cave biomes' palette, after every carver, ore and underground stamp, so it rewrites only the plain
        // stone they left (ore counts, pockets, pools and cave life unchanged), and before the underground ruins,
        // which own their rooms. The cells were classified up front (Stage.CaveBiomeMap); this only dresses them
        if (caves is not null)
            CaveBiomes.Stamp(blocks, caves, worldX0, lowerBoundY, worldZ0);
        // A desert sinkhole's rim, ledge, walls and floor are sandstone, before the biome stone and the arid strata so
        // neither finds plain stone there
        SinkholeStone.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        // Each biome's own stone where the cave palette left plain rock (the frozen and desert echo cover, the
        // Charred province's whole crust): material only, after the palette so its roles read the same cells
        if (WorldGenerationConfig.CaveBiomesEnabled && Admits(stampGates, BiomeStone.WriteBand(column), lowerBoundY))
            BiomeStone.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        // The scorchlands' shards turn to obsidian and their slabs to basalt over the province's stone
        ScorchColumns.StampMaterials(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.CaveBiomes);

        // Dress the natural plain rock left below an exposed arid wall after the carvers,
        // ore and cave-feature host checks. Only that rock is replaced: air, fluids, ores,
        // cave palettes and the surface features above the ground retain their cells.
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            TerrainStrata.Stamp(blocks, column, caves, worldX0, lowerBoundY, worldZ0);
        // The leaning rocks and the dry towers last of the rock's materials, so no ore, cave palette, biome stone or stratum shows in one
        LeaningRockColumns.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        DryTowerColumns.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);

        if (Admits(stampGates, VolcanoStamp.WriteBand(), lowerBoundY))
        {
            var state = chunk.StateArray;
            VolcanoStamp.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Volcano);

        // The 3D rock first, so the floor dressing after it sees which floor cells still face water
        if (Admits(stampGates, OceanFormations.WriteBand(), lowerBoundY))
            OceanFormations.Stamp(blocks, chunk.StateArray, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.OceanFormations);
        // The soft cover over the base floor, under whatever the formations added
        if (Admits(stampGates, OceanSediment.WriteBand(), lowerBoundY))
            OceanSediment.Stamp(blocks, chunk.StateArray, column, worldX0, lowerBoundY, worldZ0);
        // The habitat stage's four generated warmth corners are read only after profile, own-column
        // and Y-band admission. A Get may miss under eviction/concurrency.
        if (Admits(stampGates, OceanHabitats.WriteBand(), lowerBoundY)
            && WorldSeed.Profile == WorldGenProfile.Dynamic && WorldGenerationConfig.WaterEnabled
            && OceanHabitatField.HasRelevantOcean(column))
        {
            var oceanField = OceanHabitatField.ReadGeneratedCorners(worldX0 >> SizeShift, worldZ0 >> SizeShift);
            OceanHabitats.Stamp(blocks, chunk.StateArray, column, worldX0, lowerBoundY, worldZ0, oceanField);
            OceanFormationCaps.Stamp(blocks, chunk.StateArray, column, worldX0, lowerBoundY, worldZ0, oceanField);
            // Plants last: they stand only in the source water every ocean stamp before them left open
            OceanFlora.Stamp(blocks, chunk.StateArray, column, worldX0, lowerBoundY, worldZ0);
        }
        timer?.Mark(Stage.OceanHabitats);

        // The rock and islets in the shallows off a coast, after the sea's own dressing (they fill only source
        // water and air) and before the snow, which settles on what they leave dry
        if (Admits(stampGates, CoastFeatures.WriteBand(), lowerBoundY))
            CoastFeatures.Stamp(blocks, chunk.StateArray, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.CoastFeatures);

        // The scattered cave dressing (webs, vines, loam, ice), after the cave palette and every natural stamp, and
        // before the dens and the rooms, which own their cells. Cave life, so a lake plan's probe skips it; Dynamic
        // only, so a Legacy world keeps generating exactly what it did
        if (generateLakes && CaveLifeConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic && Admits(stampGates, CaveDressing.WriteBand(column), lowerBoundY))
        {
            CaveDressing.Stamp(blocks, column, caves, worldX0, lowerBoundY, worldZ0);
            // The crates on the cave floors, after the pots: they stand only in cells the dressing left open
            if (CrateConfig.Enabled)
            {
                var state = chunk.StateArray;
                CaveCrates.Stamp(blocks, ref state, column, caves, worldX0, lowerBoundY, worldZ0);
                chunk.StateArray = state;
            }
        }
        timer?.Mark(Stage.CaveDressing);

        // The caves' black-powder minerals (saltpeter crust under the dry biomes, magnetite piles in the deep), after
        // the dressing and before the dens and rooms, which own their cells; a lake plan's probe skips them like cave life
        if (generateLakes && (MineralConfig.SaltpeterEnabled || MineralConfig.MagnetiteEnabled) && WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, CaveMinerals.WriteBand(column), lowerBoundY))
        {
            var mineralState = chunk.StateArray;
            CaveMinerals.Stamp(blocks, ref mineralState, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = mineralState;
        }
        timer?.Mark(Stage.CaveMinerals);

        // The desert sinkholes, after the cave palette, the strata and the cave dressing, so their banded walls keep
        // their blocks and no web hangs in a sunlit shaft
        if (WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, DesertSinkholes.WriteBand(worldX0, worldZ0), lowerBoundY))
        {
            var state = chunk.StateArray;
            DesertSinkholes.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.DesertSinkholes);

        // The underground jungle: the great forested cavern land, dug and dressed whole after every natural stamp, so nothing
        // grows over its floor or fills its rivers, and before the dens and the rooms, which keep clear of it. Dynamic only
        if (UnderJungleLand.Active && Admits(stampGates, UnderJungleStamp.WriteBand(), lowerBoundY))
        {
            var state = chunk.StateArray;
            UnderJungleStamp.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.UnderJungle);

        // The spider dens: a webbed cavern and its cracks into the caves around, after the cave palette (the cavern's walls
        // keep their cave's rock) and before the underground ruins, whose sealed rooms keep their walls where they meet one
        if (SpiderDenConfig.Enabled && Admits(stampGates, SpiderDenStamp.WriteBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            SpiderDenStamp.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.SpiderDens);

        // The abandoned outposts: a propped hall, its huts and the galleries that bridge the caves they cross, after
        // the dens (an outpost keeps clear of one) and before the sealed rooms, which keep their walls. Its sites
        // were planned before this chunk's fill began (OutpostSites.Prepare)
        if (outposts && Admits(stampGates, OutpostStamp.WriteBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            OutpostStamp.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0, stampGates);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Outposts);

        // Sealed underground rooms and their waystone chambers, after the deep features and the cave life, so no
        // geode, mushroom, formation, gravel pocket or pool is left inside a room. A room's loot chests take their
        // own cells' cave biomes as their tiers from the same map
        if (WorldFeatureConfig.RuinsEnabled
            && Admits(stampGates, RuinPlacement.UndergroundBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            RuinPlacement.StampUnderground(blocks, ref state, worldX0, lowerBoundY, worldZ0, caves);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.RuinsUnderground);

        if (WaystonesEnabled && Admits(stampGates, WaystonePlacement.UndergroundBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            WaystonePlacement.StampUnderground(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.WaystonesUnderground);

        // Buried dungeons after the sealed rooms (a dungeon's walls win where they meet), before the snow settles on
        // their entrances
        if (WorldFeatureConfig.DungeonsEnabled && Admits(stampGates, DungeonPlacement.WriteBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            DungeonPlacement.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Dungeons);

        // The old railways last of the underground structures, so nothing closes a line: a tunnel cuts through a sealed
        // ruin room it meets (it keeps clear of dungeons, RailLinks), and an outpost's station opens off its gallery. Dynamic only
        if (railways && Admits(stampGates, RailTunnelStamp.WriteBand(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            RailTunnelStamp.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        // The wasps' paper nests under the ceilings and crowns of the insects' home, once nothing digs there any more; cave
        // life, so a lake plan's probe skips it
        if (generateLakes)
        {
            var state = chunk.StateArray;
            WaspNestPlacement.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.RailTunnels);

        // The mountain trails' floors, over the strata's bands and before the snow and the surface scatter
        if (column.Trails is { } trails && Admits(stampGates, TrailPaving.WriteBand(trails), lowerBoundY))
            TrailPaving.Stamp(blocks, column, trails, worldX0, lowerBoundY, worldZ0);

        // The mountain passages' ground, walls and roof, for the same reasons
        if (column.Passages is { } passages && Admits(stampGates, PassageDressing.WriteBand(passages), lowerBoundY))
            PassageDressing.Stamp(blocks, column, passages, worldX0, lowerBoundY, worldZ0);

        // The hill outcrops' rock, after every deep and palette pass (the strata and the cave palettes would recolor its
        // stone) and before the snow and the surface scatter, whose plants then grow only on the grass beside it
        if (Admits(stampGates, HillOutcropStamp.WriteBand(column, neighborhoodMaxHeight), lowerBoundY))
            HillOutcropStamp.Stamp(blocks, chunk.StateArray, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.HillOutcrops);

        // The big lone boulders, with the outcrops and for the same reasons; the trees, logs and small boulders before
        // them already kept their trunks off the rock (BigBoulders.IsNear)
        if (Admits(stampGates, BigBoulderStamp.WriteBand(column, neighborhoodMaxHeight), lowerBoundY))
            BigBoulderStamp.Stamp(blocks, chunk.StateArray, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.BigBoulders);

        // Frozen-only ice spikes go down before the snow, so a spike keeps its base cell
        if (WorldGenerationConfig.SnowAndIceEnabled
            && Admits(stampGates, IceSpikeGenerator.WriteBand(column, neighborhoodMaxHeight), lowerBoundY))
            IceSpikeGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.IceSpikes);

        // Last of the cold features: freezes cold surface water to ice, then lays snow on the dry
        // ground and the ice sheet that is left. The canopy pass is never gated: its leaves can come
        // from trees rooted in neighbor columns, up to TreeGenerator.ReachUp above their ground.
        if (WorldGenerationConfig.SnowAndIceEnabled)
        {
            if (Admits(stampGates, SnowGenerator.GroundWriteBand(column), lowerBoundY))
                SnowGenerator.StampGround(blocks, column, worldX0, lowerBoundY, worldZ0);
            SnowGenerator.StampCanopy(blocks, column, worldX0, worldZ0);
        }

        timer?.Mark(Stage.Snow);

        // A stamp's WriteBand is every world y its own code can write (derived from that code, not
        // from tuning), so a stamp whose band misses this chunk cannot change a cell here and
        // skipping it is bit-identical. The marks stay unconditional so the stage layout holds.
        if (WorldFeatureConfig.PebblesEnabled && Admits(stampGates, PebbleGenerator.WriteBand(column), lowerBoundY))
            PebbleGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Pebbles);

        // After the pebbles, so a stick never takes a pile's cell, and before the flowers and the grass, which fill in
        // around it
        if (WorldFeatureConfig.SticksEnabled && Admits(stampGates, StickGenerator.WriteBand(column), lowerBoundY))
        {
            var state = chunk.StateArray;
            StickGenerator.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Sticks);

        // Before the flowers and foliage, so their per-column scatter fills in around a clump
        // instead of eating into it
        if (WorldFeatureConfig.CottonEnabled && Admits(stampGates, CottonGenerator.WriteBand(column), lowerBoundY))
            CottonGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Cotton);

        if (WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, WildCropGenerator.WriteBand(column), lowerBoundY))
            WildCropGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.WildCrops);

        // After the small clumps, which stay as they are, and before the flowers and foliage, which fill a field's gaps
        if (Admits(stampGates, WheatFields.WriteBand(column), lowerBoundY))
            WheatFields.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.WheatFields);

        if (WorldFeatureConfig.DesertFloraEnabled
            && Admits(stampGates, DesertFloraGenerator.WriteBand(column), lowerBoundY))
            DesertFloraGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.DesertFlora);

        if (BeachConfig.Enabled && Admits(stampGates, BeachProps.WriteBand(column), lowerBoundY))
        {
            var state = chunk.StateArray;
            BeachProps.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.BeachProps);

        // Before the jungle's own bushes and cover, which leave the river country's ground to it
        if (JungleRivers.Active && Admits(stampGates, RiverCountryFlora.WriteBand(column), lowerBoundY))
            RiverCountryFlora.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.RiverCountry);

        if (WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, JungleBushGenerator.WriteBand(column), lowerBoundY))
            JungleBushGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.JungleBushes);

        if (WorldFeatureConfig.FlowersEnabled && Admits(stampGates, FlowerGenerator.WriteBand(column), lowerBoundY))
            FlowerGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Flowers);

        if (WorldFeatureConfig.FoliageEnabled && Admits(stampGates, FoliageGenerator.WriteBand(column), lowerBoundY))
            FoliageGenerator.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        // The high turf's own tufts and flowers
        if (column.Alpine is not null && Admits(stampGates, AlpineFlora.WriteBand(column), lowerBoundY))
            AlpineFlora.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Foliage);

        // The oasis's own undergrowth, flowers and bank rocks, after the plain cover so it clears the desert scrub
        if (WorldFeatureConfig.OasesEnabled && Admits(stampGates, OasisFlora.WriteBand(column), lowerBoundY))
            OasisFlora.Stamp(blocks, column, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Oasis);

        // Vines on the cliff faces, after the ground cover so a strand's foot never takes a tuft's cell
        if (WorldFeatureConfig.FoliageEnabled && WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, CliffVineGenerator.WriteBand(column, neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            CliffVineGenerator.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }

        // The mega arches' vines (only on mild, moist sites), with the cliff vines
        if (WorldFeatureConfig.FoliageEnabled && MegaArchSites.Active
            && Admits(stampGates, MegaArchVines.WriteBand(worldX0, worldZ0), lowerBoundY))
        {
            var state = chunk.StateArray;
            MegaArchVines.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.CliffVines);

        // The earth pillars' stone strata and their rare cobwebbed alcove chest (Uplands): after the strata, so their
        // stone stays plain, and after the surface scatter, so no plant or vine stands in an alcove or its mouth
        if (Admits(stampGates, EarthPillarStamp.WriteBand(column), lowerBoundY))
        {
            var state = chunk.StateArray;
            EarthPillarStamp.Stamp(blocks, ref state, column, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.EarthPillars);

        // The waterfalls, after every surface plant and scatter so nothing stands in a fall or on a spring, and
        // before the towers, whose footprint a fall stays out of
        if (WorldSeed.Profile == WorldGenProfile.Dynamic
            && Admits(stampGates, WaterfallStamp.WriteBand(worldX0, worldZ0), lowerBoundY))
        {
            var state = chunk.StateArray;
            WaterfallStamp.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Waterfalls);

        // Raised water's openings (a cave under or beside a river above the sea level) are plugged after the falls, so no
        // stamp opens one afterwards (ElevatedWaterSeal); the identity where no water stands above the sea level
        if (Admits(stampGates, ElevatedWaterSeal.WriteBand(column, (int)chunk.Position.X, (int)chunk.Position.Z), lowerBoundY))
        {
            var state = chunk.StateArray;
            ElevatedWaterSeal.Stamp(blocks, ref state, column, (int)chunk.Position.X, (int)chunk.Position.Z, lowerBoundY);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.WaterSeal);

        // The battle towers: after the heightmap-reading scatter (snow, pebbles, cotton, flowers,
        // foliage), which would otherwise float inside a tower's cleared interior, and before the
        // sky layers. A tower writes every cell of its disc from its foundation to its top, air
        // included, so it clears the terrain and trees inside. Never reaches hell or the sky bands.
        if (WorldGenerationConfig.TowersEnabled
            && Admits(stampGates, TowerPlacement.Band(neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            TowerPlacement.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Towers);

        // The igloos, after the snow and scatter for the towers' reason: an igloo writes every cell of its halls, air
        // included, so nothing floats inside. Each chunk copies only its own part of the igloo's blueprint.
        if (IglooConfig.Enabled
            && Admits(stampGates, IglooSites.Band(neighborhoodMinHeight, neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            IglooSites.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Igloos);

        // The shipwrecks on the wide beaches, after the palms and the scatter for the same reason
        if (ShipwreckConfig.Enabled
            && Admits(stampGates, ShipwreckSites.Band(neighborhoodMinHeight, neighborhoodMaxHeight), lowerBoundY))
        {
            var state = chunk.StateArray;
            ShipwreckSites.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Shipwrecks);

        // The desert pyramids: their bricks into the mass the heightmap raised (so the far LOD and the sun already see
        // it), their rooms, stairs and crypt carved through it, after the scatter so they clear what stood on the steps.
        // A site rejects a chunk outside its rows itself; most chunk columns pay a few hash and box rejects.
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
        {
            var state = chunk.StateArray;
            PyramidPlacement.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Pyramids);

        // The jungle shrines the same way: whatever the way down runs through, its walls close it off
        if (JungleShrinePlacement.Active)
        {
            var state = chunk.StateArray;
            JungleShrinePlacement.Stamp(blocks, ref state, worldX0, lowerBoundY, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.JungleShrines);

        // The sky layers, into air only: a chunk straddling the cloud slab under a tall tree's reach
        StampSky(chunk, blocks, worldX0, lowerBoundY, worldZ0, stampGates, timer);

        // Last of every overworld stamp, so nothing but its own vulcanite writes over it: the barrier
        // band between the overworld and hell. Its core takes every cell, carved air and fluids
        // included, so it is gapless.
        if (WorldGenerationConfig.BarrierEnabled && Admits(stampGates, BarrierGenerator.WriteBand(), lowerBoundY))
            BarrierGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Barrier);

        // Hell under the barrier band: it overwrites every cell at or below HellTopY, so only the
        // chunk straddling hell's top gets here with any (wholly hell chunks took the path above)
        var inHell = WorldGenerationConfig.HellEnabled && Admits(stampGates, HellGenerator.WriteBand(), lowerBoundY);
        if (inHell)
            HellGenerator.Stamp(blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.Hell);
        StampVulcanite(blocks, worldX0, lowerBoundY, worldZ0, stampGates);
        timer?.Mark(Stage.Vulcanite);
        if (inHell)
            StampHellTrees(chunk, blocks, worldX0, lowerBoundY, worldZ0);
        timer?.Mark(Stage.HellTrees);
        StampHellFormations(blocks, column, worldX0, lowerBoundY, worldZ0, stampGates, generateLakes);
        timer?.Mark(Stage.HellFormations);
        StampHellRuins(chunk, blocks, worldX0, lowerBoundY, worldZ0, stampGates, timer);
        // Every rock is laid now: each formation chain takes its root's
        StampFormationRocks(blocks, generateLakes);
        timer?.Mark(Stage.FormationRocks);

        // Plan against the completed terrain, including geodes/structures that can open walls.
        // Probe generation omits lakes/cave life and owns scratch/map storage, so it cannot
        // recurse or overwrite this worker's in-progress chunk. Each chunk stamps its own share.
        if (generateLakes && WorldGenerationConfig.LavaEnabled)
            CaveLavaLakes.Stamp(blocks, chunk.StateArray, worldX0, lowerBoundY, worldZ0);

        Finish(chunk, blocks, column, lowerBoundY, timer, genStart, generateLakes);
    }

    /// <summary>Whether the chunk whose floor is <paramref name="worldY0"/> meets any sky layer's band.</summary>
    internal static bool InSkyLayers(int worldY0) =>
        (WorldGenerationConfig.CloudPatchesEnabled && CloudPatchGenerator.WriteBand().Reaches(worldY0))
        || (SkyIslandConfig.CloudSeaEnabled && CloudSeaGenerator.WriteBand().Reaches(worldY0))
        || (SkyIslandConfig.SkyIslandsEnabled && SkyIslandGenerator.WriteBand().Reaches(worldY0))
        || (SkyCloudBatches.Live && SkyCloudBatches.WriteBand().Reaches(worldY0));

    /// <summary>The sky layers' stamps, each gated by its band: the solid cloud patches, the cloud sea, the
    /// sky islands with their balancing stones and their trees, then their structures and the Lost Gardens and last the cloud batches, which write only air and so
    /// never cover what the islands laid. The clouds' bands are disjoint and each writes only air (a tree also over the
    /// islands' plants and vines).</summary>
    internal static void StampSky(Chunk chunk, ushort[] blocks, int worldX0, int worldY0, int worldZ0, bool stampGates = true,
        WorldgenStageTimer? timer = null)
    {
        if (WorldGenerationConfig.CloudPatchesEnabled && Admits(stampGates, CloudPatchGenerator.WriteBand(), worldY0))
            CloudPatchGenerator.Stamp(blocks, worldX0, worldY0, worldZ0);
        timer?.Mark(Stage.Clouds);

        if (SkyIslandConfig.CloudSeaEnabled && Admits(stampGates, CloudSeaGenerator.WriteBand(), worldY0))
            CloudSeaGenerator.Stamp(blocks, worldX0, worldY0, worldZ0);
        timer?.Mark(Stage.CloudSea);

        if (SkyIslandConfig.SkyIslandsEnabled && Admits(stampGates, SkyIslandGenerator.WriteBand(), worldY0))
        {
            SkyIslandGenerator.Stamp(blocks, worldX0, worldY0, worldZ0);
            var state = chunk.StateArray;
            SkyGrowths.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
            BalancingStones.Stamp(blocks, worldX0, worldY0, worldZ0);
        }
        timer?.Mark(Stage.SkyIslands);

        if (SkyIslandConfig.SkyIslandsEnabled && Admits(stampGates, SkyTrees.WriteBand(), worldY0))
        {
            // Through a local like the overworld trees: a ref to the volatile state field is refused
            var state = chunk.StateArray;
            SkyTrees.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.SkyTrees);

        if (WorldFeatureConfig.RuinsEnabled && SkyIslandConfig.SkyIslandsEnabled
            && Admits(stampGates, RuinPlacement.SkyBand(), worldY0))
        {
            var state = chunk.StateArray;
            RuinPlacement.StampSky(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.RuinsSky);

        if (WaystonesEnabled && SkyIslandConfig.SkyIslandsEnabled && Admits(stampGates, WaystonePlacement.SkyBand(), worldY0))
        {
            var state = chunk.StateArray;
            WaystonePlacement.StampSky(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.WaystonesSky);

        if (WorldFeatureConfig.CitadelsEnabled && SkyIslandConfig.SkyIslandsEnabled && Admits(stampGates, RuinPlacement.SkyBand(), worldY0))
        {
            var state = chunk.StateArray;
            SkyCitadels.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Citadels);

        if (GardenConfig.GardensEnabled && SkyIslandConfig.SkyIslandsEnabled && Admits(stampGates, SkyIslandGenerator.WriteBand(), worldY0))
        {
            var state = chunk.StateArray;
            GardenPlacement.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Gardens);

        if (SkyHomes.Live && Admits(stampGates, SkyHomes.WriteBand(), worldY0))
        {
            var state = chunk.StateArray;
            SkyHomes.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.Homes);

        if (SkyCloudBatches.Live && Admits(stampGates, SkyCloudBatches.WriteBand(), worldY0))
            SkyCloudBatches.Stamp(blocks, worldX0, worldY0, worldZ0);
        timer?.Mark(Stage.CloudBatches);
    }

    // The waystone satellites stand only beside ruins, so they need both switches
    private static readonly bool WaystonesEnabled = WorldFeatureConfig.RuinsEnabled && WorldFeatureConfig.WaystonesEnabled;

    /// <summary>The vulcanite ore (<see cref="VulcaniteGenerator.Stamp"/>) over the basalt the barrier band and hell
    /// just laid, before any hell tree or ruin writes over the cavern and after every other stamp of the band.</summary>
    private static void StampVulcanite(ushort[] blocks, int worldX0, int worldY0, int worldZ0, bool stampGates)
    {
        if (WorldGenerationConfig.VulcaniteEnabled && Admits(stampGates, VulcaniteGenerator.WriteBand(), worldY0))
            VulcaniteGenerator.Stamp(blocks, worldX0, worldY0, worldZ0);
        // Hell's sulfur pockets on the faces of its rock, after the ore (vulcanite keeps its basalt); Dynamic only
        if (MineralConfig.SulfurEnabled && WorldSeed.Profile == WorldGenProfile.Dynamic && Admits(stampGates, SulfurDeposits.HellWriteBand(), worldY0))
            SulfurDeposits.StampHell(blocks, worldX0, worldY0, worldZ0);
    }

    /// <summary>The hell trees crossing the chunk (<see cref="HellTrees.Stamp"/>), after the hell stamp,
    /// through a local like the overworld trees: a ref to the volatile state field is refused.</summary>
    private static void StampHellTrees(Chunk chunk, ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        var state = chunk.StateArray;
        HellTrees.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
        chunk.StateArray = state;
    }

    /// <summary>Hell's caverns grow cave formations by the overworld's rules (<see cref="CaveFormationChains"/>), under hell's
    /// top and before its ruins, which then own their footprint (Dynamic only).</summary>
    private static void StampHellFormations(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0,
        bool stampGates, bool generateLakes)
    {
        if (generateLakes && WorldSeed.Profile == WorldGenProfile.Dynamic && WorldFeatureConfig.CaveFormationsEnabled
            && WorldGenerationConfig.HellEnabled && Admits(stampGates, HellGenerator.WriteBand(), worldY0))
            CaveFormationChains.Stamp(blocks, column, worldX0, worldY0, worldZ0, WorldGenerationConfig.HellTopY);
    }

    /// <summary>Each formation chain takes the rock of its root, or goes where that is no rock (Dynamic only), after
    /// every other stamp has laid its blocks (<see cref="CaveFormationRocks"/>).</summary>
    private static void StampFormationRocks(ushort[] blocks, bool generateLakes)
    {
        if (generateLakes && WorldSeed.Profile == WorldGenProfile.Dynamic && WorldFeatureConfig.CaveFormationsEnabled)
            CaveFormationRocks.Apply(blocks);
    }

    /// <summary>The hell ruins crossing the chunk (<see cref="RuinPlacement.StampHell"/>), their waystones
    /// (<see cref="WaystonePlacement.StampHell"/>) and the basalt ruins (<see cref="BasaltRuinPlacement.Stamp"/>), after the
    /// hell stamp and its trees, through a local like the trees: a ref to the volatile state field is refused.</summary>
    private static void StampHellRuins(Chunk chunk, ushort[] blocks, int worldX0, int worldY0, int worldZ0, bool stampGates,
        WorldgenStageTimer? timer)
    {
        if (WorldFeatureConfig.RuinsEnabled && Admits(stampGates, HellGenerator.WriteBand(), worldY0))
        {
            var state = chunk.StateArray;
            RuinPlacement.StampHell(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.RuinsHell);

        if (WaystonesEnabled && Admits(stampGates, HellGenerator.WriteBand(), worldY0))
        {
            var state = chunk.StateArray;
            WaystonePlacement.StampHell(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.WaystonesHell);

        // Last, so a basalt ruin in a hall's core stands whole over anything else hell put there
        if (WorldFeatureConfig.BasaltRuinsEnabled && Admits(stampGates, HellGenerator.WriteBand(), worldY0))
        {
            var state = chunk.StateArray;
            BasaltRuinPlacement.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
            chunk.StateArray = state;
        }
        timer?.Mark(Stage.RuinsBasalt);
    }

    /// <summary>The tail every filled chunk shares: the palette build (<see cref="ChunkBlocks.FromDense"/>) that
    /// hands the chunk its storage, the solid count, the sky-cover flag, the fluid frontier and the ready flag.</summary>
    private static void Finish(Chunk chunk, ushort[] blocks, ColumnData column, int lowerBoundY,
        WorldgenStageTimer? timer, long genStart, bool recordStatistics)
    {
        // Carving removed an unknown number of blocks; a recount off the compact storage is cheaper than
        // bookkeeping. The legacy tower-brick marker comes from its palette (exactly the ids present).
        var storage = ChunkBlocks.FromDense(blocks);
        chunk.Storage = storage;
        chunk.SolidCount = storage.CountNonAir();
        chunk.MayHaveSkyCover = BlockType.ContainsSkyCover(storage.IdSpan);
        var state = chunk.StateArray;
        LootChestSeal.Seal(blocks, ref state, storage.IdSpan);
        chunk.StateArray = state;
        timer?.Mark(Stage.SolidCount);

        // Inspect the final palette, after every stamp: cave water above the lava band was
        // previously missed by the sea-fill flag. A settled lake still reports no frontier.
        foreach (var id in storage.IdSpan)
        {
            if (!BlockType.IsFluid(id)) continue;
            ScanFluidFrontier(chunk, blocks, column, lowerBoundY);
            break;
        }
        timer?.Mark(Stage.FluidFrontier);

        chunk.IsBlockDataReady = true;
        if (recordStatistics) WorldgenStats.AddChunk(System.Diagnostics.Stopwatch.GetTimestamp() - genStart);
    }

    /// <summary>Whether a feature stamp runs in the chunk whose floor is <paramref name="worldY0"/>:
    /// always with the gates off, else only when its <see cref="StampBand"/> reaches the chunk.</summary>
    private static bool Admits(bool stampGates, StampBand band, int worldY0) => !stampGates || band.Reaches(worldY0);

    // How many chunk columns away the site of a boulder, a desert well, a skeleton or a fallen log can lie
    // and still write into a chunk: its farthest horizontal reach in blocks, rounded up to chunks
    private static readonly int FeatureReachChunks =
        Math.Max(
            (Math.Max(Math.Max(Math.Max(Math.Max(BoulderGenerator.HorizontalReach, DesertWellGenerator.FootprintRadius),
                 DesertSkeletons.Reach),
                 WorldFeatureConfig.FallenLogMaxLength), Math.Max(HillOutcrops.Reach, BigBoulders.Reach)) + Chunk.Size - 1)
            / Chunk.Size,
            // A tower's band reads NeighborhoodHeights' maximum as an upper bound on its ground, so the scan
            // must reach the tower's center column from every chunk its footprint covers. Free while
            // TreeGenerator.ReachChunkRadius >= 2 (it is 2 today); kept so the band never under-covers.
            (TowerPlacement.Reach + Chunk.Size - 1) / Chunk.Size);

    /// <summary>
    /// The lowest <see cref="ColumnData.MinHeight"/> and the tallest <see cref="ColumnData.MaxHeight"/> over the
    /// chunk columns within <c>max(TreeGenerator.ReachChunkRadius, FeatureReachChunks)</c> of (cx, cz), the own
    /// column included, so they bound every ground height within that many chunks: the trees' reach for the
    /// above-the-terrain early-out and the trees' band, and the neighbor-site scenery's bands.
    /// </summary>
    internal static (int Min, int Max) NeighborhoodHeights(int cx, int cz)
    {
        var reach = Math.Max(TreeGenerator.ReachChunkRadius, FeatureReachChunks);
        var minHeight = int.MaxValue;
        var maxHeight = int.MinValue;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var neighbor = ColumnCache.Get(cx + dx, cz + dz);
            if (neighbor.MinHeight < minHeight) minHeight = neighbor.MinHeight;
            if (neighbor.MaxHeight > maxHeight) maxHeight = neighbor.MaxHeight;
        }
        return (minHeight, maxHeight);
    }

    /// <summary>
    /// Collects the fluid cells that could already move when this chunk loads into
    /// <see cref="Chunk.FluidFrontier"/>. The sea is generated as static sources, so without this a
    /// cave or an entrance that breached it would leave a wall of water standing beside worldgen
    /// air forever — nothing schedules those cells, since only block edits do.
    ///
    /// Generated water keeps the carved rule: only neighbors at or below their column's natural
    /// terrain top count (see <see cref="FluidWakeRules.IsWakeTarget"/>), since that is what a
    /// carver opened, and open air above the terrain is deliberately excluded so a generated sea
    /// never wakes across a ravine, a beach or a hillside. Minecraft's generated water is static
    /// the same way. A restored chunk can also hold fluid the player poured: a non-source
    /// (mid-flow) cell is always reported, and a source above both its own column's terrain top
    /// and water level — which generated water and lava never are — wakes against any
    /// replaceable neighbor. Generated fluid is always a source at or below one of those two,
    /// so a generated chunk's frontier is exactly the carved rule's.
    ///
    /// +Y is deliberately not tested: every sea-surface cell has air above it and water never
    /// flows upward, so including it would report a useless 256 cells per surface chunk.
    /// Neighbors across a chunk border are left to the main-thread pass, which can wait until
    /// both chunks are loaded, so this only ever reads this chunk's own blocks and stays as
    /// thread-safe as the rest of worldgen.
    /// </summary>
    internal static void ScanFluidFrontier(Chunk chunk, ushort[] blocks, ColumnData column, int lowerBoundY)
    {
        List<ushort>? frontier = null;

        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
        {
            var i = Idx(x, y, z);
            if (!FluidWakeRules.HoldsFlow(blocks[i])) continue;
            // A flooded wheel's state byte holds the level under its own state
            var id = blocks[i];
            var level = chunk.GetLocalState(x, y, z);
            FloodedBlocks.See(ref id, ref level);

            var fluidY = lowerBoundY + y;
            var column2D = (x << SizeShift) | z;
            var fluidHeight = column.Heights[column2D];
            var fluidWaterLevel = column.WaterLevel[column2D];

            var exposed = !FluidState.IsSource(level)
                          || (x > 0 && IsWakeTarget(blocks, column, lowerBoundY, x - 1, y, z, fluidY, fluidHeight, fluidWaterLevel))
                          || (x < SizeMask && IsWakeTarget(blocks, column, lowerBoundY, x + 1, y, z, fluidY, fluidHeight, fluidWaterLevel))
                          || (z > 0 && IsWakeTarget(blocks, column, lowerBoundY, x, y, z - 1, fluidY, fluidHeight, fluidWaterLevel))
                          || (z < SizeMask && IsWakeTarget(blocks, column, lowerBoundY, x, y, z + 1, fluidY, fluidHeight, fluidWaterLevel))
                          || (y > 0 && IsWakeTarget(blocks, column, lowerBoundY, x, y - 1, z, fluidY, fluidHeight, fluidWaterLevel));
            if (!exposed) continue;

            frontier ??= [];
            frontier.Add((ushort)i);
        }

        chunk.FluidFrontier = frontier?.ToArray();
    }

    /// <summary>Whether a chunk-local neighbor is somewhere the fluid beside it may wake into
    /// (<see cref="FluidWakeRules.IsWakeTarget"/> with this chunk's column data).</summary>
    private static bool IsWakeTarget(ushort[] blocks, ColumnData column, int lowerBoundY, int x, int y, int z,
        int fluidY, int fluidColumnHeight, int fluidColumnWaterLevel) =>
        FluidWakeRules.IsWakeTarget(blocks[Idx(x, y, z)], lowerBoundY + y,
            column.Heights[(x << SizeShift) | z], fluidY, fluidColumnHeight, fluidColumnWaterLevel);

    /// <summary>
    /// Floods every air cell up to each column's own water level (see
    /// <see cref="ColumnData.WaterLevel"/>) in a wet column — an ocean floor, or a lake or river bed
    /// — so oceans, lakes, rivers and sea-floor caves all fill while the dry land basins stay dry.
    /// A lake's level is its own surface, so the pond rests in the ground it was dug into instead of
    /// reaching sea level. Wetness reads the column's <see cref="ColumnData.Bed"/>: a ravine that
    /// merely cut a dry column below its level holds no water, while a ravine under the ocean just
    /// deepens it (the cut is faded out across every other water body, see
    /// <c>TerrainGenerator.RavineCutFade</c>). A <see cref="ColumnData.LavaPool"/> column (a lake centered in
    /// Charred land, or a river past the Charred line) floods with lava instead, and a water column beside one
    /// (<see cref="LavaPoolCrust.IsQuenched"/>) is plugged with obsidian, so the two fluids never touch. Generated fluid is always a source (state 0), which
    /// is what an untouched
    /// state byte reads as, so nothing is written to <c>_state</c> here. A pure per-column function
    /// of world position like the rest of worldgen: neighbors agree at their borders with no shared
    /// state. The final palette, after every feature, decides whether to scan a fluid frontier. A column whose water stands
    /// above the sea level floods only over its own top (a funky column's band base, so the hollows under an overhang
    /// fill): its caves stay dry, and <see cref="ElevatedWaterSeal"/> plugs the
    /// openings beside and under the water instead, so a raised river or lake never drains into one.
    /// </summary>
    internal static void FillWater(ushort[] blocks, ColumnData column, int worldX0, int lowerBoundY, int worldZ0)
    {
        // The chambers stay dry under the sea, sealed off from the flooded caves round them (asked for once, lazily)
        ChamberSeaSeal? seal = null;
        var sealAsked = false;
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
        {
            var local = (x << SizeShift) | z;
            var level = column.WaterLevel[local];
            if (column.Bed[local] >= level) continue;

            var top = Math.Min(level - lowerBoundY, Size - 1);
            if (top < 0) continue;
            var bottom = HighRivers.Active && level > WorldGenerationConfig.SeaLevel
                ? Math.Max(0, column.UndergroundTop(local) + 1 - lowerBoundY) : 0;

            if (column.LavaPool[local])
            {
                FillPool(blocks, column, x, z, worldX0, lowerBoundY, worldZ0, top, LavaGenerator.LavaBlock,
                    LavaPoolCrust.CrustBlock);
                continue;
            }
            if (column.OilPool[local])
            {
                FillPool(blocks, column, x, z, worldX0, lowerBoundY, worldZ0, top, OilPools.OilBlock, OilPoolDressing.TarBlock);
                continue;
            }
            var fluid = LavaPoolCrust.IsQuenched(column, x, z, worldX0, worldZ0) ? LavaPoolCrust.CrustBlock
                : TerrainGenerator.SeaBlock;
            if (!sealAsked) (seal, sealAsked) = (ChamberSeaSeal.For(column, worldX0, lowerBoundY, worldZ0), true);
            for (var y = bottom; y <= top; y++)
            {
                var i = Idx(x, y, z);
                if (blocks[i] != BlockType.Air) continue;
                blocks[i] = seal?.Fill(x, y, z, fluid) ?? fluid;
            }
        }
    }

    /// <summary>
    /// Floods a lava or oil column (<see cref="ColumnData.LavaPool"/>, <see cref="ColumnData.OilPool"/>) with
    /// <paramref name="fluid"/> from its bed up to its level, never into a cave under the bed. A cell whose fluid could
    /// spill (<see cref="LavaPoolCrust.Holds"/>: a side or the bed under it open, a cave carved through a wall included) is
    /// plugged with <paramref name="plug"/> instead (lava's obsidian, oil's tar sand), so a generated pool always stands
    /// contained and nothing wakes.
    /// </summary>
    private static void FillPool(ushort[] blocks, ColumnData column, int x, int z, int worldX0, int lowerBoundY,
        int worldZ0, int top, ushort fluid, ushort plug)
    {
        var local = (x << SizeShift) | z;
        var from = Math.Max(0, column.Bed[local] + 1 - lowerBoundY);
        for (var y = from; y <= top; y++)
        {
            var i = Idx(x, y, z);
            if (blocks[i] != BlockType.Air) continue;
            blocks[i] = LavaPoolCrust.Holds(blocks, column, x, y, z, worldX0, lowerBoundY, worldZ0) ? fluid : plug;
        }
    }

    /// <summary>
    /// Rots dirt touching the fresh sea to mud on the spot, so worldgen ground spawns muddy
    /// instead of waiting for the fluid tick's watch to convert it. In-chunk neighbors read
    /// straight off this chunk's blocks; across a chunk border the sea is a pure function of
    /// the neighbor column's height, so that is tested analytically. A cave flood breaching
    /// across a border is left to the fluid tick, the same split <see cref="ScanFluidFrontier"/>
    /// uses: worldgen stays a pure per-chunk function with no cross-chunk block reads.
    /// </summary>
    private static void StampMud(ushort[] blocks, ColumnData column, int worldX0, int lowerBoundY, int worldZ0)
    {
        // A chunk starting above every level this column can hold water at can neither hold any
        // nor touch any within one cell
        if (lowerBoundY > Math.Max(column.MaxWaterLevel, WorldGenerationConfig.SeaLevel) + 1) return;

        var dirt = TerrainGenerator.SoilBlock;
        var water = TerrainGenerator.SeaBlock;
        var mud = TerrainGenerator.MudBlock;
        // Most underground chunks hold none
        if (!blocks.AsSpan().Contains(dirt)) return;

        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
        {
            if (blocks[Idx(x, y, z)] != dirt) continue;
            if (TouchesSeaWater(blocks, x, y, z, worldX0, lowerBoundY, worldZ0, water))
                blocks[Idx(x, y, z)] = mud;
        }
    }

    /// <summary>
    /// Whether any of the 26 cells around a chunk-local cell holds water: a direct block read
    /// inside this chunk, or the same <see cref="TerrainGenerator.IsWaterColumn"/> test
    /// <see cref="FillWater"/> is built on outside it. (It was a plain height test before lakes
    /// and rivers, when any below-waterline column held water; that is no longer true.)
    /// </summary>
    private static bool TouchesSeaWater(ushort[] blocks, int x, int y, int z, int worldX0, int lowerBoundY, int worldZ0, ushort water)
    {
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dy == 0 && dz == 0) continue;

            var nx = x + dx;
            var ny = y + dy;
            var nz = z + dz;
            if (nx >= 0 && ny >= 0 && nz >= 0 && nx < Size && ny < Size && nz < Size)
            {
                if (blocks[Idx(nx, ny, nz)] == water) return true;
                continue;
            }

            var wx = worldX0 + x + dx;
            var wy = lowerBoundY + y + dy;
            var wz = worldZ0 + z + dz;
            var neighbor = ColumnCache.Get(wx >> SizeShift, wz >> SizeShift);
            var local = ((wx & SizeMask) << SizeShift) | (wz & SizeMask);
            if (wy > neighbor.Heights[local] && wy <= neighbor.WaterLevel[local] && !neighbor.LavaPool[local]
                && !LavaPoolCrust.IsQuenched(neighbor, wx & SizeMask, wz & SizeMask, wx & ~SizeMask, wz & ~SizeMask))
                return true;
        }

        return false;
    }
}
