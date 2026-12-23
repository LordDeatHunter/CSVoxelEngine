using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>
/// The sea's edge: no feature leaves a dry column under the sea level beside the sea's water, which would stand as a
/// wall of water against a dry hole (an oasis basin levelled on a desert coast, a ravine trench cut up to the shore).
/// The hashed basins that keep their ground dry (oases, meteor craters) never meet the sea at all.
/// </summary>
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

    [Fact]
    public void TheDesertCoastOasisOfTheReportStandsAsSeaNotAsADryBowl()
    {
        // Seed 304621033 rolled an oasis on a desert island at (-7561, -1966) whose footprint ran into the sea: its
        // basin was levelled to a pond 13 under the sea level and kept dry, a bowl standing in the ocean
        WorldSeed.Apply(304621033, WorldGenProfile.Dynamic);
        try
        {
            Assert.False(OasisGenerator.IsDisc(-7561, -1966));
            var holes = DryHolesBesideTheSea(-7561 - 48, -1966 - 48, 96);
            Assert.True(holes.Count == 0, $"dry holes beside the sea: {string.Join(" ", holes)}");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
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

    [Fact]
    public void NoOasisOrMeteorCraterMeetsTheSea()
    {
        WorldSeed.Apply(304621033, WorldGenProfile.Dynamic);
        try
        {
            // The sites nearest the coast (their center's ocean weight well up): each footprint and the columns beside
            // its edge hold no sea water
            var checkedSites = 0;
            for (var cellX = -80; cellX <= 80 && checkedSites < 6; cellX++)
            for (var cellZ = -80; cellZ <= 80 && checkedSites < 6; cellZ++)
            {
                if (OasisGenerator.SiteOf(cellX, cellZ) is not { } site || !Coastal(site.X, site.Z)) continue;
                AssertNoSeaWithin(site.X, site.Z, WorldFeatureConfig.OasisRadius + 1, "oasis");
                checkedSites++;
            }
            Assert.True(checkedSites > 0, "no coastal oasis found");

            checkedSites = 0;
            for (var cellX = -40; cellX <= 40 && checkedSites < 12; cellX++)
            for (var cellZ = -40; cellZ <= 40 && checkedSites < 12; cellZ++)
            {
                if (!MeteorGenerator.TryGetCrater(cellX, cellZ, out var x, out var z, out var radius) || !Coastal(x, z))
                    continue;
                AssertNoSeaWithin(x, z, radius + 1, "crater");
                checkedSites++;
            }
            Assert.True(checkedSites > 0, "no coastal crater found");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static bool Coastal(int x, int z)
    {
        TerrainGenerator.BiomeWeights(x, z, out var ocean, out _);
        return ocean > 0.15f;
    }

    private static void AssertNoSeaWithin(int x, int z, int radius, string what)
    {
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
            if (dx * dx + dz * dz <= radius * radius)
                Assert.False(IsSeaWater(x + dx, z + dz), $"{what} at ({x},{z}) meets the sea at ({x + dx},{z + dz})");
    }
}
