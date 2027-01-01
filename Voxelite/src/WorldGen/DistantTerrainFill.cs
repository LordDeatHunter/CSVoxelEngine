using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.WorldGen;

/// <summary>
/// A generated chunk as it looks from kilometers away: the real terrain columns, water, rock bands, snow, falls, towers,
/// pyramids and sky, by the very stamps <see cref="ChunkTerrainFill"/> runs and in its order, without what a cell a whole
/// chunk wide cannot show: the caves and everything in them, the ores, the ground cover (but the wheat fields) and the small scenery. Trees stand
/// where they root in typical shapes of their species (<see cref="DistantTrees"/>). A pure function of world position like
/// the real fill, at about a tenth of its cost; its blocks only ever become far-LOD cells, never a playable chunk.
/// </summary>
internal static class DistantTerrainFill
{
    /// <summary>Fills <paramref name="chunk"/> (built with <c>generateBlockData: false</c>). Any thread.</summary>
    internal static void Fill(Chunk chunk)
    {
        var blocks = ChunkBlocks.DenseScratch;
        Array.Clear(blocks);
        var (cx, cz) = ((int)chunk.Position.X, (int)chunk.Position.Z);
        var (x0, y0, z0) = (cx * Size, chunk.LowerBoundY, cz * Size);
        var column = ColumnCache.Get(cx, cz);
        byte[]? state = null;

        if (y0 <= Math.Max(column.MaxHeight, column.MaxWaterLevel) + 1) FillGround(blocks, ref state, column, cx, cz, y0);
        if (BambooStamp.WriteBand(column).Reaches(y0)) BambooStamp.Stamp(blocks, ref state, column, x0, y0, z0);
        if (WorldGenerationConfig.TreesEnabled) DistantTrees.Stamp(blocks, x0, y0, z0);
        if (WorldGenerationConfig.SnowAndIceEnabled)
        {
            if (SnowGenerator.GroundWriteBand(column).Reaches(y0)) SnowGenerator.StampGround(blocks, column, x0, y0, z0);
            SnowGenerator.StampCanopy(blocks, column, x0, z0);
        }

        // The one ground cover broad enough to color the land from afar
        if (WheatFields.WriteBand(column).Reaches(y0)) WheatFields.Stamp(blocks, column, x0, y0, z0);

        if (WorldSeed.Profile == WorldGenProfile.Dynamic && WaterfallStamp.WriteBand(x0, z0).Reaches(y0))
            WaterfallStamp.Stamp(blocks, ref state, x0, y0, z0);
        if (WorldGenerationConfig.TowersEnabled && y0 <= TowerPlacement.TopReaching(x0, z0))
            TowerPlacement.Stamp(blocks, ref state, x0, y0, z0);
        if (WorldSeed.Profile == WorldGenProfile.Dynamic) PyramidPlacement.Stamp(blocks, ref state, x0, y0, z0);
        JungleShrinePlacement.Stamp(blocks, ref state, x0, y0, z0);
        if (ChunkTerrainFill.InSkyLayers(y0)) ChunkTerrainFill.StampSky(chunk, blocks, x0, y0, z0);

        chunk.Storage = ChunkBlocks.FromDense(blocks);
        chunk.IsBlockDataReady = true;
    }

    // The ground and its water, in the rock and soil the real fill gives them
    private static void FillGround(ushort[] blocks, ref byte[]? state, ColumnData column, int cx, int cz, int y0)
    {
        var (x0, z0) = (cx * Size, cz * Size);
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
        {
            var i = (x << SizeShift) | z;
            ColumnCache.GenerateColumn(blocks, cx, cz, x, z, column.Heights[i], column.Bed[i], column.DirtDepth[i], y0,
                column.GroundBiome(i), column);
        }

        if (WorldGenerationConfig.WaterEnabled) ChunkTerrainFill.FillWater(blocks, column, x0, y0, z0);
        SaltFlats.Stamp(blocks, x0, y0, z0, crusts: false);
        MirePits.Stamp(blocks, column, x0, y0, z0);
        SinkholeStone.Stamp(blocks, column, x0, y0, z0);
        if (WorldGenerationConfig.CaveBiomesEnabled && BiomeStone.WriteBand(column).Reaches(y0))
            BiomeStone.Stamp(blocks, column, x0, y0, z0);
        ScorchColumns.StampMaterials(blocks, x0, y0, z0);
        if (WorldSeed.Profile == WorldGenProfile.Dynamic) TerrainStrata.Stamp(blocks, column, null, x0, y0, z0);
        LeaningRockColumns.Stamp(blocks, column, x0, y0, z0);
        DryTowerColumns.Stamp(blocks, column, x0, y0, z0);
        if (column.Passages is { } passages && PassageDressing.WriteBand(passages).Reaches(y0))
            PassageDressing.Stamp(blocks, column, passages, x0, y0, z0);
        if (VolcanoStamp.WriteBand().Reaches(y0)) VolcanoStamp.Stamp(blocks, ref state, column, x0, y0, z0);
    }
}
