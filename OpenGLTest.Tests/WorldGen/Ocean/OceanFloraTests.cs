using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>Where the sea's plants grow and what the stamp may write.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OceanFloraTests
{
    private const float Heart = 1f;   // a forest or meadow noise at the patch's heart
    private const float Outside = -1f;

    [Fact]
    public void KelpGrowsOnlyInsideAForestAndItsDepthBand()
    {
        var deep = WorldFeatureConfig.OceanKelpMaxDepth;
        Assert.Equal(0, OceanFlora.KelpHeight(Outside, 0f, 1f, 20));
        Assert.Equal(0, OceanFlora.KelpHeight(Heart, 0f, 1f, WorldFeatureConfig.OceanKelpMinDepth - 1));
        Assert.Equal(0, OceanFlora.KelpHeight(Heart, 0f, 1f, deep + 1));
        Assert.Equal(0, OceanFlora.KelpHeight(Heart, 0.999f, 1f, 20));
        Assert.True(OceanFlora.KelpHeight(Heart, 0f, 1f, 20) > 0);
    }

    [Fact]
    public void AStalkAlwaysLeavesOpenWaterOverItAndGrowsWithItsRoll()
    {
        for (var depth = WorldFeatureConfig.OceanKelpMinDepth; depth <= WorldFeatureConfig.OceanKelpMaxDepth; depth++)
        {
            var previous = 0;
            for (var roll = 0f; roll <= 1f; roll += 0.05f)
            {
                var height = OceanFlora.KelpHeight(Heart, 0f, roll, depth);
                Assert.True(height <= depth - WorldFeatureConfig.OceanKelpSurfaceClearance,
                    $"a {height}-cell stalk in {depth} cells of water reaches the surface");
                Assert.True(height >= previous);
                previous = height;
            }
        }
    }

    [Fact]
    public void SeagrassKeepsToItsMeadowAndTheShallowFloor()
    {
        Assert.False(OceanFlora.HasSeagrass(Outside, 0f, 8));
        Assert.False(OceanFlora.HasSeagrass(Heart, 0f, WorldFeatureConfig.OceanSeagrassMinDepth - 1));
        Assert.False(OceanFlora.HasSeagrass(Heart, 0f, WorldFeatureConfig.OceanSeagrassMaxDepth + 1));
        Assert.True(OceanFlora.HasSeagrass(Heart, 0f, 8));
    }

    [Fact]
    public void TheStampOnlyReplacesSourceWaterInAStalkStandingOnTheFloor()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var water = TerrainGenerator.SeaBlock;
            var stone = TerrainGenerator.RockBlock;
            var kelp = ContentRegistry.RequireBlock("kelp").Id;
            var seagrass = ContentRegistry.RequireBlock("seagrass").Id;
            const int floorY = -20;
            const int worldY0 = -32;
            var floorLocal = floorY - worldY0;
            var planted = 0;
            for (var chunk = 0; chunk < 40 && planted == 0; chunk++)
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                Array.Fill(blocks, water);
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var y = 0; y <= floorLocal; y++)
                    blocks[Chunk.Idx(x, y, z)] = stone;
                var before = (ushort[])blocks.Clone();

                OceanFlora.Stamp(blocks, null, OceanColumn(floorY), chunk << Chunk.SizeShift, worldY0, 0);

                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var y = 0; y < Chunk.Size; y++)
                {
                    var index = Chunk.Idx(x, y, z);
                    if (blocks[index] == before[index]) continue;
                    planted++;
                    Assert.Equal(water, before[index]);
                    Assert.True(blocks[index] == kelp || blocks[index] == seagrass);
                    // Every plant cell stands on the floor or on its own stalk
                    var below = blocks[Chunk.Idx(x, y - 1, z)];
                    Assert.True(y - 1 == floorLocal ? below == stone : below == blocks[index]);
                }
            }
            Assert.True(planted > 0, "no plant grew in the scanned chunks");
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    private static ColumnData OceanColumn(int floorY)
    {
        const int area = Chunk.Size * Chunk.Size;
        var heights = new int[area];
        var biomes = new Biome[area];
        var water = new int[area];
        Array.Fill(heights, floorY);
        Array.Fill(biomes, Biome.Ocean);
        Array.Fill(water, WorldGenerationConfig.SeaLevel);
        return new ColumnData(heights, new byte[area], new float[area], new float[area], biomes,
            (int[])heights.Clone(), water);
    }
}
