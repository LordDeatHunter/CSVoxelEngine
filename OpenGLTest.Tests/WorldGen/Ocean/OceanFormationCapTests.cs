using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>Formation tops take a cap only where rock faces open source water from below it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OceanFormationCapTests
{
    private const int FloorY = -40;
    private const int WorldY0 = -48;

    [Fact]
    public void OnlyRockWithSourceWaterOverItIsCappedAndTheFloorIsLeftAlone()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var water = TerrainGenerator.SeaBlock;
            var stone = TerrainGenerator.RockBlock;
            var floorLocal = FloorY - WorldY0;
            var capped = 0;
            for (var chunk = 0; chunk < 8; chunk++)
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                Array.Fill(blocks, water);
                // Every column: a stone floor, then a two-cell stone ledge with water over and under it
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    for (var y = 0; y <= floorLocal; y++) blocks[Chunk.Idx(x, y, z)] = stone;
                    blocks[Chunk.Idx(x, floorLocal + 3, z)] = stone;
                    blocks[Chunk.Idx(x, floorLocal + 4, z)] = stone;
                }
                var before = (ushort[])blocks.Clone();

                OceanFormationCaps.Stamp(blocks, null, OceanColumn(), chunk << Chunk.SizeShift, WorldY0, 0,
                    new OceanHabitatField(0.5f, 0.5f, 0.5f, 0.5f));

                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var index = Chunk.Idx(x, y, z);
                    if (blocks[index] == before[index]) continue;
                    // Only the ledge's upper cell faces water from below it
                    Assert.Equal(floorLocal + 4, y);
                    Assert.NotEqual(water, blocks[index]);
                    capped++;
                }
            }
            Assert.True(capped > 0, "no formation top was capped in the scanned chunks");
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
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
