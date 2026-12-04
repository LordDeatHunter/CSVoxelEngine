using System;
using VoxelEngine.Core;
using Xunit;

namespace VoxelEngine.Tests.Core;

/// <summary>
/// Pins the one rule <see cref="OpenSimplex2Batch"/> exists under: a batched sample is bit for bit the scalar
/// FastNoiseLite noise at that point, for one octave and for FBm, at any coordinate (negative, fractional, at a rounding
/// boundary, far from the origin) and for any batch length (the AVX2 lanes and the scalar tail). Worldgen output is a
/// pure function of position and seed, and the ore lattice stamps take their samples from the batch while the point
/// queries take them from the scalar noise, so any difference would be a seam between the two.
/// </summary>
public sealed class OpenSimplex2BatchTests
{
    [Theory]
    [InlineData(1337, 0.05f, 1)]
    [InlineData(-42, 0.0137f, 1)]
    [InlineData(7, 0.31f, 1)]
    [InlineData(1337 + 93, 0.08f, 2)]
    [InlineData(int.MaxValue, 0.021f, 3)]
    public void EveryBatchedSampleEqualsTheScalarNoiseBitForBit(int seed, float frequency, int octaves)
    {
        var noise = new OpenSimplex2Batch(seed, frequency, octaves);
        var scalar = OpenSimplex2Batch.CreateScalar(seed, frequency, octaves);
        var random = new Random(seed ^ octaves);

        // 4099 points: not a multiple of the lane count, so the scalar tail runs too
        const int count = 4099;
        var xs = new float[count];
        var ys = new float[count];
        var zs = new float[count];
        for (var i = 0; i < count; i++)
        {
            switch (i % 4)
            {
                case 0:
                    // Lattice-style integer coordinates, as the ore stamps pass them
                    xs[i] = random.Next(-300_000, 300_000);
                    ys[i] = random.Next(-2_000, 2_000);
                    zs[i] = random.Next(-300_000, 300_000);
                    break;
                case 1:
                    xs[i] = (float)(random.NextDouble() * 400 - 200);
                    ys[i] = (float)(random.NextDouble() * 400 - 200);
                    zs[i] = (float)(random.NextDouble() * 400 - 200);
                    break;
                case 2:
                    // Coordinates whose rotated, scaled value lands near a rounding boundary or zero
                    xs[i] = (random.Next(-64, 64) + 0.5f) / frequency;
                    ys[i] = -xs[i];
                    zs[i] = random.Next(-3, 3) * 0.5f / frequency;
                    break;
                default:
                    xs[i] = (float)((random.NextDouble() - 0.5) * 2e6);
                    ys[i] = (float)((random.NextDouble() - 0.5) * 1e3);
                    zs[i] = (float)((random.NextDouble() - 0.5) * 2e6);
                    break;
            }
        }

        var results = new float[count];
        noise.GetNoise(xs, ys, zs, results);

        for (var i = 0; i < count; i++)
        {
            var expected = scalar.GetNoise(xs[i], ys[i], zs[i]);
            if (BitConverter.SingleToInt32Bits(expected) != BitConverter.SingleToInt32Bits(results[i]))
                Assert.Fail($"point {i} ({xs[i]}, {ys[i]}, {zs[i]}): batch {results[i]:R} != scalar {expected:R}");
            Assert.Equal(expected, noise.GetNoise(xs[i], ys[i], zs[i]));
        }
    }
}
