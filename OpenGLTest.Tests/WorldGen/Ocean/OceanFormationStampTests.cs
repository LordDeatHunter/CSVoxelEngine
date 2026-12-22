using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>The formation stamp against its own point query, on synthetic all-water ocean columns.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OceanFormationStampTests
{
    private const int FloorY = -60;

    [Fact]
    public void TheStampWritesExactlyThePointQueryIntoSourceWaterAcrossChunkSeams()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var water = TerrainGenerator.SeaBlock;
            var (chunkX, chunkZ) = FindFormationChunk();
            var rockCells = 0;

            // Two chunks sharing a face, each stamped alone: every cell equals the world-position query,
            // so the pair agrees along the seam without either reading the other
            for (var side = 0; side < 2; side++)
            {
                var worldX0 = (chunkX + side) << Chunk.SizeShift;
                var worldZ0 = chunkZ << Chunk.SizeShift;
                const int worldY0 = -48;
                var column = OceanColumn();
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                Array.Fill(blocks, water);
                var state = new byte[blocks.Length];
                // One flowing cell and one foreign block the stamp must leave alone
                var flowing = Chunk.Idx(3, 2, 3);
                var foreign = Chunk.Idx(5, 2, 5);
                state[flowing] = 3;
                blocks[foreign] = TerrainGenerator.SandBlock;

                OceanFormations.Stamp(blocks, state, column, worldX0, worldY0, worldZ0);

                Assert.Equal(water, blocks[flowing]);
                Assert.Equal(TerrainGenerator.SandBlock, blocks[foreign]);
                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var index = Chunk.Idx(x, y, z);
                    if (index == flowing || index == foreign) continue;
                    var expected = OceanFormations.IsRockAt(worldX0 + x, worldY0 + y, worldZ0 + z, true,
                        WorldGenerationConfig.SeaLevel, FloorY);
                    Assert.Equal(expected, blocks[index] != water);
                    if (expected) rockCells++;
                }
            }
            Assert.True(rockCells > 0, "the chosen chunks hold no formation rock");
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    [Fact]
    public void LegacyAndNonOceanColumnsAreLeftUntouched()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var (chunkX, chunkZ) = FindFormationChunk();
            var water = TerrainGenerator.SeaBlock;

            var land = OceanColumn();
            Array.Fill(land.Biomes, Biome.Forest);
            var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
            Array.Fill(blocks, water);
            OceanFormations.Stamp(blocks, null, land, chunkX << Chunk.SizeShift, -48, chunkZ << Chunk.SizeShift);
            Assert.All(blocks, id => Assert.Equal(water, id));

            WorldSeed.Apply(1337, WorldGenProfile.Legacy);
            OceanFormations.Stamp(blocks, null, OceanColumn(), chunkX << Chunk.SizeShift, -48, chunkZ << Chunk.SizeShift);
            Assert.All(blocks, id => Assert.Equal(water, id));
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    // A chunk column whose corner carries full-strength formations, found from the pure column rule
    private static (int ChunkX, int ChunkZ) FindFormationChunk()
    {
        for (var cx = -200; cx <= 200; cx++)
        for (var cz = -200; cz <= 200; cz += 4)
            if (OceanFormations.ColumnStrength(cx << Chunk.SizeShift, cz << Chunk.SizeShift, true,
                    WorldGenerationConfig.SeaLevel, FloorY, out _) > 0.9f)
                return (cx, cz);
        throw new InvalidOperationException("no formation region in the scanned chunks");
    }

    private static ColumnData OceanColumn()
    {
        const int area = Chunk.Size * Chunk.Size;
        var heights = new int[area];
        var biomes = new Biome[area];
        var water = new int[area];
        Array.Fill(heights, FloorY);
        Array.Fill(biomes, Biome.Ocean);
        Array.Fill(water, WorldGenerationConfig.SeaLevel);
        return new ColumnData(heights, new byte[area], new float[area], new float[area], biomes,
            (int[])heights.Clone(), water);
    }
}
