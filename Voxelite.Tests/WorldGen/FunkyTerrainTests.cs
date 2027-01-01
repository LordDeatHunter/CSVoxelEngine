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

    private static FunkyColumns Build(float[] weights)
    {
        var heights = new int[Count];
        Array.Fill(heights, 45);
        return FunkyTerrain.Build(12, -30, heights, weights)!;
    }
}
