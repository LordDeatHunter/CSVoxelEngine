using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Funky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The funky terrain's rules: weight 0 leaves a column untouched, the density is a pure function of
/// position and seed, the band stays clear of the sea and the ceiling, and exposed tops wear the top block.</summary>
[Collection("Worldgen seed")]
public sealed class FunkyTerrainTests
{
    private const int Count = Chunk.Size * Chunk.Size;

    [Fact]
    public void AllZeroWeightsBuildNothingAndKeepTheHeights()
    {
        TestContent.EnsureLoaded();
        var heights = new int[Count];
        for (var i = 0; i < Count; i++) heights[i] = 40 + i % 7;
        var copy = (int[])heights.Clone();

        Assert.Null(FunkyTerrain.Build(3, -5, heights, new float[Count]));
        Assert.Equal(copy, heights);
    }

    [Fact]
    public void ZeroWeightColumnsBesideFunkyOnesKeepTheirHeightAndHaveNoBand()
    {
        TestContent.EnsureLoaded();
        var heights = new int[Count];
        Array.Fill(heights, 50);
        var weights = new float[Count];
        for (var i = 0; i < Count; i += 2) weights[i] = 1f;

        var funky = FunkyTerrain.Build(7, 11, heights, weights);

        Assert.NotNull(funky);
        for (var i = 1; i < Count; i += 2)
        {
            Assert.Equal(UInt128.Zero, funky!.Solid[i]);
            Assert.Equal(50, heights[i]);
        }
    }

    [Fact]
    public void FunkyHeightIsTheBandTopAndTheBandStaysInsideItsReach()
    {
        TestContent.EnsureLoaded();
        var heights = new int[Count];
        Array.Fill(heights, 60);
        var weights = new float[Count];
        Array.Fill(weights, 1f);

        var funky = FunkyTerrain.Build(-2, 9, heights, weights)!;

        for (var i = 0; i < Count; i++)
        {
            var solid = funky.Solid[i];
            Assert.Equal(UInt128.One, solid & UInt128.One);
            Assert.Equal(FunkyColumns.TopOf(funky.Base[i], solid), heights[i]);
            Assert.True(funky.Base[i] >= 60 - FunkyTerrainConfig.Reach - 2);
            Assert.True(heights[i] < funky.Base[i] + 128);
            Assert.True(funky.LowestBase <= funky.Base[i]);
        }
    }

    [Fact]
    public void TheDensityIsAPureFunctionOfPositionAndSeed()
    {
        TestContent.EnsureLoaded();
        var weights = new float[Count];
        Array.Fill(weights, 0.8f);
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var a = Build(weights);
            WorldSeed.Apply(WorldSeed.Default + 1, WorldGenProfile.Dynamic);
            var other = Build(weights);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var b = Build(weights);

            Assert.Equal(a.Solid, b.Solid);
            Assert.Equal(a.Base, b.Base);
            Assert.NotEqual(a.Solid, other.Solid);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void LegacyWorldsAndWaterGetNoFunk()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -4000; x <= 4000; x += 97)
                Assert.Equal(0f, FunkyTerrain.Weight(x, x * 0.7f, 80, Biome.Forest, 0f, 0f, 0f, TerrainGenerator.NoWater));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var x = -4000; x <= 4000; x += 97)
            {
                Assert.Equal(0f, FunkyTerrain.Weight(x, x * 0.7f, 80, Biome.Forest, 0f, 0f, 0f, 70));
                Assert.Equal(0f, FunkyTerrain.Weight(x, x * 0.7f, 80, Biome.Ocean, 1f, 0f, 0f, TerrainGenerator.NoWater));
                Assert.Equal(0f, FunkyTerrain.Weight(x, x * 0.7f, 80, Biome.Forest, 0f, 0f, 1f, TerrainGenerator.NoWater));
            }
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void GeneratedFunkyColumnsAreOccasionalAndStayAboveTheSeaAndUnderTheCeiling()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            int land = 0, funkyColumns = 0;
            for (var cx = -150; cx <= 150; cx += 6)
            for (var cz = -150; cz <= 150; cz += 6)
            {
                var column = ColumnCache.Get(cx, cz);
                for (var i = 0; i < Count; i++)
                {
                    if (column.WaterLevel[i] == TerrainGenerator.NoWater) land++;
                    if (column.Funky is not { } funky || funky.Solid[i] == UInt128.Zero) continue;
                    funkyColumns++;
                    Assert.True(funky.Base[i] >= WorldGenerationConfig.SeaLevel);
                    Assert.True(column.Heights[i] <= WorldGenerationConfig.DynamicReliefCeilingHeight + 1);
                    Assert.Equal(TerrainGenerator.NoWater, column.WaterLevel[i]);
                }
            }

            // Occasional: some land is funky, most is not
            Assert.True(funkyColumns > 0);
            Assert.True(funkyColumns * 4 < land);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void ExposedTopsWearTheTopBlockAndCoveredCellsSoilThenRock()
    {
        TestContent.EnsureLoaded();
        // Band from y 0: solid 0..9, air 10..12, an arch 13..15, air above
        const int bandBase = 0;
        UInt128 solid = 0;
        for (var k = 0; k <= 9; k++) solid |= UInt128.One << k;
        for (var k = 13; k <= 15; k++) solid |= UInt128.One << k;
        const ushort top = 101, soil = 102;
        var blocks = new ushort[Chunk.BlockCount];

        FunkyTerrain.FillColumn(blocks, 3, 4, 0, bandBase, solid, top, soil, soilDepth: 2);

        for (var y = 0; y < Chunk.Size; y++)
        {
            var id = blocks[Chunk.Idx(3, y, 4)];
            var isSolid = FunkyColumns.IsSolid(bandBase, solid, y);
            if (!isSolid) { Assert.Equal(BlockType.Air, id); continue; }
            var exposed = !FunkyColumns.IsSolid(bandBase, solid, y + 1);
            var cover = FunkyColumns.CoverAbove(bandBase, solid, y);
            if (exposed) Assert.Equal(top, id);
            else if (cover <= 2) Assert.Equal(soil, id);
            else Assert.Equal(TerrainGenerator.RockBlock, id);
        }
        // Both the arch's crown and the floor under it are exposed tops
        Assert.Equal(top, blocks[Chunk.Idx(3, 15, 4)]);
        Assert.Equal(top, blocks[Chunk.Idx(3, 9, 4)]);
        Assert.Equal(soil, blocks[Chunk.Idx(3, 13, 4)]);
    }

    [Fact]
    public void FilledSolidFollowsTheFunkyBandAndTheHeightmapElsewhere()
    {
        TestContent.EnsureLoaded();
        var heights = new int[Count];
        Array.Fill(heights, 70);
        var weights = new float[Count];
        for (var i = 0; i < Count; i += 3) weights[i] = 1f;
        var funky = FunkyTerrain.Build(5, 8, heights, weights)!;
        var column = new ColumnData(heights, new byte[Count], new float[Count], new float[Count], funky: funky);

        var sawHollow = false;
        for (var i = 0; i < Count; i++)
        for (var y = 0; y < 200; y++)
        {
            var expected = funky.Solid[i] != UInt128.Zero
                ? FunkyColumns.IsSolid(funky.Base[i], funky.Solid[i], y)
                : y <= heights[i];
            Assert.Equal(expected, column.IsFilledSolid(i, y));
            if (y < heights[i] && !expected) sawHollow = true;
        }
        Assert.True(sawHollow);
    }

    [Fact]
    public void TidyDropsFloatingFlecksAndPinholesButKeepsThickerRuns()
    {
        // Bits from 0: solid 0..5, air 6, solid 7..9, air 10..11, solid 12 (a fleck), air 13..14,
        // solid 15..16 (a two-cell fleck), air 17..19, solid 20..23 (a real lump), air above
        UInt128 bits = 0;
        foreach (var k in new[] { 0, 1, 2, 3, 4, 5, 7, 8, 9, 12, 15, 16, 20, 21, 22, 23 }) bits |= UInt128.One << k;

        var tidy = FunkyTerrain.Tidy(bits);

        bool At(int k) => ((tidy >> k) & UInt128.One) != UInt128.Zero;
        Assert.True(At(6));
        Assert.False(At(12));
        Assert.False(At(15) || At(16));
        for (var k = 20; k <= 23; k++) Assert.True(At(k));
        for (var k = 0; k <= 9; k++) Assert.True(At(k));
        Assert.False(At(10) || At(11) || At(24));
        Assert.Equal(tidy, FunkyTerrain.Tidy(tidy));
    }

    private static FunkyColumns Build(float[] weights)
    {
        var heights = new int[Count];
        Array.Fill(heights, 45);
        return FunkyTerrain.Build(12, -30, heights, weights)!;
    }
}
