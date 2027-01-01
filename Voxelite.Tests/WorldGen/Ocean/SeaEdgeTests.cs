using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>The sea's edge.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SeaEdgeTests
{
    public SeaEdgeTests() => TestContent.EnsureLoaded();

    private static (int Height, int Water) Column(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.WaterLevel[i]);
    }

    // A column the sea's water stands over: its level is the sea level over lower ground, in the ocean biome
    private static bool IsSeaWater(int x, int z)
    {
        var (height, water) = Column(x, z);
        return water == WorldGenerationConfig.SeaLevel && height < water && TerrainGenerator.BiomeAt(x, z) == Biome.Ocean;
    }

    private static bool IsDryUnderSea(int x, int z)
    {
        var (height, water) = Column(x, z);
        return height < WorldGenerationConfig.SeaLevel && water <= height;
    }

    // The dry columns under the sea level in the box that border a sea-water column
    private static List<(int X, int Z)> DryHolesBesideTheSea(int minX, int minZ, int size)
    {
        var holes = new List<(int X, int Z)>();
        for (var x = minX; x < minX + size; x++)
        for (var z = minZ; z < minZ + size; z++)
        {
            if (!IsDryUnderSea(x, z)) continue;
            if (IsSeaWater(x + 1, z) || IsSeaWater(x - 1, z) || IsSeaWater(x, z + 1) || IsSeaWater(x, z - 1))
                holes.Add((x, z));
        }
        return holes;
    }

    [Theory]
    // The report's coast (its oasis and a ravine cut to the shore at (-7782, -1858)), a forest beach a ravine reached
    // at (8, -85), and the origin of a third seed
    [InlineData(304621033, -7792, -2048)]
    [InlineData(987654321, -192, -288)]
    [InlineData(12345, -192, -192)]
    public void NoDryColumnUnderTheSeaLevelBordersTheSea(int seed, int minX, int minZ)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        try
        {
            var holes = DryHolesBesideTheSea(minX, minZ, 384);
            Assert.True(holes.Count == 0, $"{holes.Count} dry holes beside the sea, first {string.Join(" ", holes.GetRange(0, Math.Min(8, holes.Count)))}");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
