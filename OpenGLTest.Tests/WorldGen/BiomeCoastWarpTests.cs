using System;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// The Dynamic coast warp (<see cref="BiomeClassifier.CoastWarped"/>): it only moves where the
/// continent is sampled, never further than its stated shift, never in the spawn clearing or a
/// Legacy world, never for climate, and it makes coastlines more ragged than the smooth contour.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BiomeCoastWarpTests(ITestOutputHelper output)
{
    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7, WorldSeed.Default + 7919];

    [Fact]
    public void TheWarpedContinentIsTheUnwarpedOneSampledWithinTheShift()
    {
        TestContent.EnsureLoaded();
        try
        {
            var peak = 0f;
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                for (var x = -12000; x <= 12000; x += 61)
                for (var z = -12000; z <= 12000; z += 67)
                {
                    float wx = x, wz = z;
                    BiomeClassifier.CoastWarped(ref wx, ref wz);
                    var shift = MathF.Sqrt((wx - x) * (wx - x) + (wz - z) * (wz - z));
                    peak = MathF.Max(peak, shift);
                    Assert.True(shift <= WorldGenerationConfig.CoastWarpMaxShiftBlocks,
                        $"seed {seed} ({x}, {z}) shifted {shift} blocks");
                    Assert.Equal(BiomeClassifier.UnwarpedOceanWeight(wx, wz), BiomeClassifier.PreIslandOceanWeight(x, z));
                }
            }
            output.WriteLine($"peak shift {peak} blocks (bound {WorldGenerationConfig.CoastWarpMaxShiftBlocks})");
            // The bound is meant to be the warp's real reach, not a loose ceiling over a no-op.
            Assert.True(peak > WorldGenerationConfig.CoastWarpMaxShiftBlocks * 0.6f, $"peak shift only {peak}");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void TheWarpVanishesInTheSpawnClearingAndInLegacyWorlds()
    {
        TestContent.EnsureLoaded();
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                AssertUnwarpedWithin(WorldGenerationConfig.DynamicReliefSpawnClearStart, 7);
                // The spawn column is dry land of the climate there.
                var spawn = ColumnCache.Get(0, 0);
                Assert.NotEqual(Biome.Ocean, spawn.Biomes[0]);
                Assert.True(spawn.Heights[0] > WorldGenerationConfig.SeaLevel, $"seed {seed} spawn at {spawn.Heights[0]}");

                WorldSeed.Apply(seed, WorldGenProfile.Legacy);
                AssertUnwarpedWithin(20000f, 397);
            }
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static void AssertUnwarpedWithin(float radius, int stride)
    {
        var r = (int)radius;
        for (var x = -r; x <= r; x += stride)
        for (var z = -r; z <= r; z += stride)
        {
            if (x * (float)x + z * (float)z > radius * radius) continue;
            float wx = x, wz = z;
            BiomeClassifier.CoastWarped(ref wx, ref wz);
            Assert.Equal((float)x, wx);
            Assert.Equal((float)z, wz);
            Assert.Equal(BiomeClassifier.UnwarpedOceanWeight(x, z), BiomeClassifier.PreIslandOceanWeight(x, z));
        }
    }

    [Fact]
    public void ClimateAndTheClimateWeightsIgnoreTheWarp()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default + 7, WorldGenProfile.Dynamic);
            var warped = SampleClimateGrid();
            var warp = TerrainNoise.CoastWarp;
            Assert.NotNull(warp);
            TerrainNoise.CoastWarp = null;
            var plain = SampleClimateGrid();
            Assert.Equal(plain, warped);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static float[] SampleClimateGrid()
    {
        const int n = 24;
        var values = new float[n * n * 5];
        var i = 0;
        for (var ix = 0; ix < n; ix++)
        for (var iz = 0; iz < n; iz++)
        {
            var x = -6000f + ix * 509f;
            var z = -6000f + iz * 521f;
            BiomeClassifier.SampleClimate(x, z, out values[i], out values[i + 1]);
            // The climate half at a fixed ocean weight: everything but the continent stays put.
            BiomeClassifier.WeightsForOcean(x, z, 0.1f, out values[i + 2], out values[i + 3], out values[i + 4]);
            i += 5;
        }
        return values;
    }

    [Fact]
    public void TheWarpedCoastlineIsMoreRaggedThanTheSmoothContour()
    {
        TestContent.EnsureLoaded();
        try
        {
            int warped = 0, plain = 0;
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                // Shore crossings along east-west transects, one block apart: a wandering coast
                // crosses each line more often than the smooth contour it bends.
                for (var z = -8000; z <= 8000; z += 500)
                {
                    var wasWarpedSea = false;
                    var wasPlainSea = false;
                    for (var x = -8000; x <= 8000; x++)
                    {
                        var warpedSea = BiomeClassifier.PreIslandOceanWeight(x, z) >= WorldGenerationConfig.OceanShoreWeight;
                        var plainSea = BiomeClassifier.UnwarpedOceanWeight(x, z) >= WorldGenerationConfig.OceanShoreWeight;
                        if (x > -8000 && warpedSea != wasWarpedSea) warped++;
                        if (x > -8000 && plainSea != wasPlainSea) plain++;
                        wasWarpedSea = warpedSea;
                        wasPlainSea = plainSea;
                    }
                }
            }
            output.WriteLine($"shore crossings: warped {warped}, smooth {plain}");
            Assert.True(plain > 0, "no coast crossed the transects");
            Assert.True(warped > plain, $"warped {warped} vs smooth {plain}");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }
}
