using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Coast;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Coast;

/// <summary>
/// The features off a Dynamic coast (<see cref="CoastFeatures"/>): sites stand only in the shallow band
/// beside land and only on Dynamic worlds, every shape fits inside its cell's margin (so a chunk reads one
/// site), an arch leaves a passage at the waterline under a solid span, and the stamp writes only air and
/// source water above a column's floor.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CoastFeatureTests
{
    private const int CellRange = 220;

    public CoastFeatureTests() => TestContent.EnsureLoaded();

    [Fact]
    public void SitesStandOnlyInTheShallowsBesideLand()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var sites = 0;
            for (var cx = -CellRange; cx <= CellRange; cx += 3)
            for (var cz = -CellRange; cz <= CellRange; cz += 3)
            {
                if (CoastFeatures.SiteIn(cx, cz) is not { } site) continue;
                sites++;
                var column = ColumnCache.Get(site.X >> Chunk.SizeShift, site.Z >> Chunk.SizeShift);
                var ci = ((site.X & Chunk.SizeMask) << Chunk.SizeShift) | (site.Z & Chunk.SizeMask);
                Assert.Equal(Biome.Ocean, column.Biomes[ci]);
                Assert.Equal(WorldGenerationConfig.SeaLevel, column.WaterLevel[ci]);
                Assert.InRange(WorldGenerationConfig.SeaLevel - column.Heights[ci], CoastConfig.FeatureMinDepth,
                    CoastConfig.FeatureMaxDepth);
                Assert.True(BiomeClassifier.FoldedOceanWeight(site.X, site.Z, out _, out _, out _)
                            <= CoastConfig.FeatureMaxOceanWeight);
                // The site stays in its own cell with the margin around it
                Assert.Equal(cx, site.X >> CoastConfig.FeatureCellShift);
                Assert.Equal(cz, site.Z >> CoastConfig.FeatureCellShift);
            }
            Assert.True(sites > 0, "no coastal feature in the sampled area");

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var cx = -CellRange; cx <= CellRange; cx += 3)
            for (var cz = -CellRange; cz <= CellRange; cz += 3)
                Assert.Null(CoastFeatures.SiteIn(cx, cz));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void EveryShapeFitsInsideItsCellMarginAndFootprint()
    {
        foreach (CoastFeatureKind kind in Enum.GetValues(typeof(CoastFeatureKind)))
        for (var i = 0; i < 500; i++)
        {
            var hash = SplitMix64.Mix((ulong)(i * 7919 + (int)kind));
            var shape = new CoastFeatureShape(new CoastFeatureSite(0, 0, kind, Biome.Forest, hash));
            Assert.True(shape.Reach <= CoastConfig.FeatureMargin, $"{kind} reaches {shape.Reach}");
            Assert.True(shape.MaxTop <= WorldGenerationConfig.SeaLevel + CoastConfig.FeatureMaxReach - 1);
            // Nothing solid outside the reach
            Assert.False(shape.IsSolid(shape.Reach + 1, WorldGenerationConfig.SeaLevel, 0));
            Assert.False(shape.IsSolid(0, WorldGenerationConfig.SeaLevel, -shape.Reach - 1));
            // The 2D footprint bound never skips a column holding a solid cell
            if (i % 10 != 0) continue;
            for (var x = -shape.Reach; x <= shape.Reach; x++)
            for (var z = -shape.Reach; z <= shape.Reach; z++)
            {
                if (shape.Covers(x, z)) continue;
                for (var y = WorldGenerationConfig.SeaLevel - 16; y <= shape.MaxTop; y++)
                    Assert.False(shape.IsSolid(x, y, z), $"{kind} solid outside its footprint at ({x}, {y}, {z})");
            }
        }
    }

    [Fact]
    public void AnArchLeavesAPassageAtTheWaterlineUnderASolidSpan()
    {
        var sea = WorldGenerationConfig.SeaLevel;
        for (var i = 0; i < 200; i++)
        {
            var shape = new CoastFeatureShape(new CoastFeatureSite(0, 0, CoastFeatureKind.Arch, Biome.Forest,
                SplitMix64.Mix((ulong)i * 104729)));
            // The center column: open at and just over the water, rock higher up (the span)
            Assert.False(shape.IsSolid(0, sea, 0));
            Assert.False(shape.IsSolid(0, sea + 1, 0));
            Assert.False(shape.IsSolid(0, sea - 3, 0));
            var spanAbove = false;
            for (var y = sea + 2; y <= shape.MaxTop; y++)
                spanAbove |= shape.IsSolid(0, y, 0);
            Assert.True(spanAbove, $"arch {i} has no span over its middle");
        }
    }

    [Fact]
    public void TheStampWritesOnlyAirAndSourceWaterAboveTheFloor()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var stamped = 0;
            for (var cx = -CellRange; cx <= CellRange && stamped < 6; cx++)
            for (var cz = -CellRange; cz <= CellRange && stamped < 6; cz++)
            {
                if (CoastFeatures.SiteIn(cx, cz) is not { } site) continue;
                stamped++;
                var chunkX = site.X >> Chunk.SizeShift;
                var chunkZ = site.Z >> Chunk.SizeShift;
                var column = ColumnCache.Get(chunkX, chunkZ);
                // A chunk at the waterline, filled with a solid sentinel below the floor, water to the sea and air above
                var y0 = WorldGenerationConfig.SeaLevel - Chunk.Size / 2;
                var blocks = new ushort[Chunk.BlockCount];
                var stone = TerrainGenerator.RockBlock;
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                {
                    var y = y0 + ly;
                    var floor = column.Heights[(x << Chunk.SizeShift) | z];
                    blocks[Chunk.Idx(x, ly, z)] = y <= floor ? stone
                        : y <= WorldGenerationConfig.SeaLevel ? TerrainGenerator.SeaBlock : BlockType.Air;
                }
                var before = (ushort[])blocks.Clone();
                CoastFeatures.Stamp(blocks, null, column, chunkX << Chunk.SizeShift, y0, chunkZ << Chunk.SizeShift);

                var changed = 0;
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                {
                    var index = Chunk.Idx(x, ly, z);
                    if (blocks[index] == before[index]) continue;
                    changed++;
                    Assert.True(before[index] == BlockType.Air || before[index] == TerrainGenerator.SeaBlock);
                    Assert.True(y0 + ly > column.Heights[(x << Chunk.SizeShift) | z]);
                }
                Assert.True(changed > 0, $"the site at ({site.X}, {site.Z}) stamped nothing at the waterline");
            }
            Assert.True(stamped > 0);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void EachClimateRaisesItsOwnFeatures()
    {
        // The jungle's coast never raises a rock arch; the frozen coast never a soft islet
        for (var roll = 0f; roll < 1f; roll += 0.01f)
        {
            Assert.NotEqual(CoastFeatureKind.Arch, CoastFeatures.KindFor(Biome.Jungle, roll));
            Assert.NotEqual(CoastFeatureKind.Islet, CoastFeatures.KindFor(Biome.Frozen, roll));
        }
    }
}
