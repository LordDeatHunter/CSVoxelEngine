using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Funky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The funky terrain's rules: weight 0 leaves a column untouched, the density is a pure function of
/// position and seed, the band stays clear of the sea and the ceiling, exposed tops wear the top block over a stone
/// underside, the cleanup leaves no small floating mass and no deep hollow, drips keep the walk-under headroom and
/// cave stamps stay out of the hollows.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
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
                    // A sealed band is a sculpted form's (a mega arch, a scorched shard, slab or rock), which stands on
                    // whatever floor it was given, not the funky terrain's
                    if (funky.Sealed?[i] == true) continue;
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

        FunkyTerrain.FillColumn(blocks, 3, 4, 0, bandBase, solid, top, soil, soilDepth: 2, wetTop: int.MinValue,
            dryTop: top, drySoil: soil);

        for (var y = 0; y < Chunk.Size; y++)
        {
            var id = blocks[Chunk.Idx(3, y, 4)];
            var isSolid = FunkyColumns.IsSolid(bandBase, solid, y);
            if (!isSolid) { Assert.Equal(BlockType.Air, id); continue; }
            var exposed = !FunkyColumns.IsSolid(bandBase, solid, y + 1);
            var cover = FunkyColumns.CoverAbove(bandBase, solid, y);
            var underside = FunkyColumns.SolidBelow(bandBase, solid, y) < FunkyTerrainConfig.UndersideRock;
            if (exposed) Assert.Equal(top, id);
            else if (cover <= 2 && !underside) Assert.Equal(soil, id);
            else Assert.Equal(TerrainGenerator.RockBlock, id);
        }
        // Both the arch's crown and the floor under it are exposed tops, and the arch's underside is stone
        Assert.Equal(top, blocks[Chunk.Idx(3, 15, 4)]);
        Assert.Equal(top, blocks[Chunk.Idx(3, 9, 4)]);
        Assert.Equal(TerrainGenerator.RockBlock, blocks[Chunk.Idx(3, 13, 4)]);
    }

    [Fact]
    public void CleanupDropsSmallFloatingMassesButKeepsLargeOnesAndThoseOnTheSide()
    {
        // Ground y 40..50 everywhere; a 2x2x2 lump inside, a 2x2x2 lump on the side and a 5x5x4 lump, all floating
        var (heights, bandBase, solid) = Flat(50);
        Box(bandBase, solid, 4, 5, 60, 61, 4, 5);
        Box(bandBase, solid, 0, 1, 60, 61, 10, 11);
        Box(bandBase, solid, 8, 12, 58, 61, 8, 12);
        Assert.True(5 * 5 * 4 >= FunkyTerrainConfig.MinFloatingCells && 2 * 2 * 2 < FunkyTerrainConfig.MinFloatingCells);

        FunkyCleanup.Clean(heights, bandBase, solid, 40, 70);

        Assert.False(FunkyColumns.IsSolid(bandBase[Index(4, 4)], solid[Index(4, 4)], 60));
        Assert.True(FunkyColumns.IsSolid(bandBase[Index(0, 10)], solid[Index(0, 10)], 60));
        Assert.True(FunkyColumns.IsSolid(bandBase[Index(10, 10)], solid[Index(10, 10)], 59));
        // The ground itself is never touched
        for (var i = 0; i < Count; i++)
            Assert.True(FunkyColumns.IsSolid(bandBase[i], solid[i], 50));
    }

    [Fact]
    public void CleanupFillsEveryHollowFartherThanTheAlcoveDepthFromOpenAir()
    {
        // Ground to y 60, a 12x12 roof over x and z 2..13 at y 64..66 with a three-high gap under it, and a sealed
        // one-cell pocket in the ground
        var (heights, bandBase, solid) = Flat(60);
        Box(bandBase, solid, 2, 13, 64, 66, 2, 13);
        solid[Index(14, 14)] &= ~(UInt128.One << (50 - bandBase[Index(14, 14)]));

        FunkyCleanup.Clean(heights, bandBase, solid, 40, 70);

        Assert.True(FunkyColumns.IsSolid(bandBase[Index(14, 14)], solid[Index(14, 14)], 50));
        for (var x = 2; x <= 13; x++)
        for (var z = 2; z <= 13; z++)
        {
            // Open air is beside the roof (x or z 1 and 14), so a gap cell is this many steps from it
            var steps = Math.Min(Math.Min(x - 1, 14 - x), Math.Min(z - 1, 14 - z));
            var i = Index(x, z);
            for (var y = 61; y <= 63; y++)
                Assert.Equal(steps > FunkyTerrainConfig.MaxAlcoveDepth, FunkyColumns.IsSolid(bandBase[i], solid[i], y));
            Assert.True(FunkyColumns.IsSolid(bandBase[i], solid[i], 66));
        }
    }

    [Fact]
    public void DripsHangOnlyUnderOverhangsAndNeverCloseAWalkUnderGap()
    {
        TestContent.EnsureLoaded();
        var hung = 0;
        for (var c = 0; c < 4000; c++)
        {
            // Ground run, then a gap of 1..12 cells and a roof of 1..4 cells, twice
            UInt128 bits = 0;
            var k = 0;
            for (; k < 4 + c % 5; k++) bits |= UInt128.One << k;
            for (var r = 0; r < 2; r++)
            {
                k += 1 + (c / 5 + r * 7) % 12;
                for (var n = 0; n < 1 + (c / 3 + r) % 4; n++, k++) bits |= UInt128.One << k;
            }

            var result = FunkyDrips.Hang(bits, c * 7, 30, -c * 3);

            Assert.Equal(bits, result & bits);
            Assert.Equal(FunkyColumns.TopOf(30, bits), FunkyColumns.TopOf(30, result));
            var added = result & ~bits;
            if (added == UInt128.Zero) continue;
            hung++;
            for (var j = 1; j < 127; j++)
            {
                if (((added >> j) & UInt128.One) == UInt128.Zero) continue;
                // An added cell hangs from solid right above it, and an added run's bottom keeps the headroom
                Assert.NotEqual(UInt128.Zero, (result >> (j + 1)) & UInt128.One);
                if (((added >> (j - 1)) & UInt128.One) != UInt128.Zero) continue;
                for (var h = 1; h <= FunkyTerrainConfig.DripHeadroom; h++)
                    Assert.Equal(UInt128.Zero, (result >> (j - h)) & UInt128.One);
            }
        }
        Assert.True(hung > 0);
    }

    [Fact]
    public void CaveStampsMeasureFromBelowEveryFunkyHollow()
    {
        TestContent.EnsureLoaded();
        var heights = new int[Count];
        Array.Fill(heights, 70);
        var weights = new float[Count];
        for (var i = 0; i < Count; i += 2) weights[i] = 1f;
        var funky = FunkyTerrain.Build(5, 8, heights, weights)!;
        var column = new ColumnData(heights, new byte[Count], new float[Count], new float[Count], funky: funky);

        for (var i = 0; i < Count; i++)
        {
            var top = column.UndergroundTop(i);
            if (funky.Solid[i] == UInt128.Zero) { Assert.Equal(heights[i], top); continue; }
            // Every cell from the underground top up to the surface that is air is a hollow under the sky, not a cave
            for (var y = 0; y < top; y++) Assert.True(column.IsFilledSolid(i, y));
        }
    }

    private static int Index(int x, int z) => (x << Chunk.SizeShift) | z;

    /// <summary>Every column funky, band from y 40, solid up to <paramref name="ground"/>.</summary>
    private static (int[] Heights, int[] Base, UInt128[] Solid) Flat(int ground)
    {
        var heights = new int[Count];
        var bandBase = new int[Count];
        var solid = new UInt128[Count];
        Array.Fill(bandBase, 40);
        for (var i = 0; i < Count; i++)
        {
            for (var y = 40; y <= ground; y++) solid[i] |= UInt128.One << (y - 40);
            heights[i] = ground;
        }
        return (heights, bandBase, solid);
    }

    private static void Box(int[] bandBase, UInt128[] solid, int x0, int x1, int y0, int y1, int z0, int z1)
    {
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
        for (var y = y0; y <= y1; y++)
            solid[Index(x, z)] |= UInt128.One << (y - bandBase[Index(x, z)]);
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
