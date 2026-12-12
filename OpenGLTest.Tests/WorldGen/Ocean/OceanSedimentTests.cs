using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>The sea floor's cover: soft on flat ground, rock where it is steep, and what the stamp may replace.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OceanSedimentTests
{
    private const float NoRegion = -1f;   // a region noise outside every outcrop

    [Fact]
    public void SteepGroundIsRockAtEveryDepthAndFlatGroundNeverIsOutsideAnOutcrop()
    {
        for (var depth = 2; depth <= 180; depth += 3)
        for (var patch = -1f; patch <= 1f; patch += 0.25f)
        for (var dither = -1f; dither <= 1f; dither += 0.5f)
        {
            Assert.Equal(OceanSedimentKind.Rock,
                OceanSediments.Classify(depth, WorldFeatureConfig.OceanRockSlope, patch, dither, NoRegion));
            Assert.NotEqual(OceanSedimentKind.Rock, OceanSediments.Classify(depth, 0, patch, dither, NoRegion));
            // A single step holds scree or the flat cover, never bare rock
            Assert.NotEqual(OceanSedimentKind.Rock, OceanSediments.Classify(depth, 1, patch, dither, NoRegion));
        }
    }

    [Fact]
    public void AnOutcropRegionTurnsFlatGroundToRock()
    {
        Assert.Equal(OceanSedimentKind.Rock, OceanSediments.Classify(40, 0, 0f, 0f, 1f));
        Assert.NotEqual(OceanSedimentKind.Rock, OceanSediments.Classify(40, 0, 0f, 0f, NoRegion));
    }

    [Fact]
    public void TheMainCoverGoesFromSandThroughMudToSiltWithDepth()
    {
        // At the middle of each zone, with a neutral patch, the zone's own cover
        OceanSedimentKind At(float depth) => OceanSediments.Classify((int)depth, 0, 0f, 0f, NoRegion);
        Assert.Equal(OceanSedimentKind.Sand, At(WorldFeatureConfig.OceanShelfDepth / 2f));
        Assert.Equal(OceanSedimentKind.Mud,
            At((WorldFeatureConfig.OceanShelfDepth + WorldFeatureConfig.OceanSlopeDepth) / 2f));
        Assert.Equal(OceanSedimentKind.Mud,
            At((WorldFeatureConfig.OceanSlopeDepth + WorldFeatureConfig.OceanBasinDepth) / 2f));
        Assert.Equal(OceanSedimentKind.Silt, At(WorldFeatureConfig.OceanBasinDepth * 2f));

        // Every soft kind turns up somewhere on flat ground
        var seen = new HashSet<OceanSedimentKind>();
        for (var depth = 2; depth <= 180; depth++)
        for (var patch = -1f; patch <= 1f; patch += 0.05f)
            seen.Add(OceanSediments.Classify(depth, 0, patch, 0f, NoRegion));
        foreach (var kind in Enum.GetValues<OceanSedimentKind>())
            Assert.Equal(kind != OceanSedimentKind.Rock, seen.Contains(kind));
    }

    [Fact]
    public void RockIsAMinorityOfTheFlatFloorInTheGeneratedSea()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            int rock = 0, total = 0;
            for (var x = -6000; x <= 6000; x += 37)
            for (var z = -6000; z <= 6000; z += 41)
            {
                total++;
                if (OceanSediments.Select(x, z, 60, 0) == OceanSedimentKind.Rock) rock++;
            }
            Assert.True(rock > 0, "no outcrop region in the sample");
            Assert.True(rock * 4 < total, $"{rock} of {total} flat columns are bare rock");
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    [Fact]
    public void TheStampCoversOnlyTheBaseFloorOfSeaColumns()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            const int floorY = -40;
            const int worldY0 = -48;
            var floorLocal = floorY - worldY0;
            var stone = TerrainGenerator.RockBlock;
            var water = TerrainGenerator.SeaBlock;
            var ore = ContentRegistry.RequireBlock("malachite_ore").Id;

            ushort[] Fill()
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                Array.Fill(blocks, water);
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var y = 0; y <= floorLocal; y++)
                    blocks[Chunk.Idx(x, y, z)] = stone;
                // A foreign block at the floor of one column
                blocks[Chunk.Idx(5, floorLocal, 5)] = ore;
                return blocks;
            }

            var changed = 0;
            for (var chunk = 0; chunk < 6; chunk++)
            {
                var blocks = Fill();
                OceanSediment.Stamp(blocks, null, Column(floorY, Biome.Ocean), chunk << Chunk.SizeShift, worldY0, 0);
                Assert.Equal(ore, blocks[Chunk.Idx(5, floorLocal, 5)]);
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var y = 0; y < Chunk.Size; y++)
                {
                    var id = blocks[Chunk.Idx(x, y, z)];
                    if (y > floorLocal) Assert.Equal(water, id);
                    else if (y <= floorLocal - WorldFeatureConfig.OceanSedimentDepth) Assert.Equal(stone, id);
                    else if (id != stone && id != ore)
                    {
                        Assert.True(OceanSediments.IsFloorBlock(id));
                        changed++;
                    }
                }
            }
            Assert.True(changed > 0, "the flat sea floor kept its bare stone");

            // Land, and a Legacy world, are left alone
            var land = Fill();
            var before = (ushort[])land.Clone();
            OceanSediment.Stamp(land, null, Column(floorY, Biome.Forest), 0, worldY0, 0);
            Assert.Equal(before, land);
            WorldSeed.Apply(1337, WorldGenProfile.Legacy);
            OceanSediment.Stamp(land, null, Column(floorY, Biome.Ocean), 0, worldY0, 0);
            Assert.Equal(before, land);
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    [Fact]
    public void SlopeIsTheLargestStepToANeighborInsideTheChunk()
    {
        var heights = new int[Chunk.Size * Chunk.Size];
        Array.Fill(heights, -40);
        heights[(8 << Chunk.SizeShift) | 8] = -37;
        Assert.Equal(3, OceanSediment.SlopeAt(heights, 8, 8));
        Assert.Equal(3, OceanSediment.SlopeAt(heights, 7, 8));
        Assert.Equal(0, OceanSediment.SlopeAt(heights, 6, 8));
        // A corner column is judged by the two neighbors it has
        Assert.Equal(0, OceanSediment.SlopeAt(heights, 0, 0));
    }

    private static ColumnData Column(int floorY, Biome biome)
    {
        const int area = Chunk.Size * Chunk.Size;
        var heights = new int[area];
        var biomes = new Biome[area];
        var water = new int[area];
        Array.Fill(heights, floorY);
        Array.Fill(biomes, biome);
        Array.Fill(water, WorldGenerationConfig.SeaLevel);
        return new ColumnData(heights, new byte[area], new float[area], new float[area], biomes,
            (int[])heights.Clone(), water);
    }
}
