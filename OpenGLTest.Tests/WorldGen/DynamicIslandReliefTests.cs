using System;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// The Dynamic island relief (<see cref="TerrainIslands.IslandProfile"/> and the offshore fade): an island's
/// share of a column never lifts the land profile and stands at most its rise budget above the sea, an open-sea
/// island never stands above its budget, a column farther offshore never holds less island or a smaller budget,
/// and the water just off a coast holds fewer and lower islands than the open sea.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DynamicIslandReliefTests(ITestOutputHelper output)
{
    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7, WorldSeed.Default + 7919];
    private const int ScanHalfExtent = 9000;
    private const int ScanStride = 23;
    private const float Tolerance = 1e-3f;

    [Fact]
    public void TheIslandShareNeverLiftsTheLandAndStaysUnderItsBudget()
    {
        var random = new Random(5);
        var capped = 0;
        for (var n = 0; n < 20000; n++)
        {
            var land = -40f + random.NextSingle() * 230f;
            var pre = WorldGenerationConfig.OceanShoreWeight
                      + random.NextSingle() * (1f - WorldGenerationConfig.OceanShoreWeight);
            var island = 0.001f + random.NextSingle() * 0.999f;
            var rise = random.NextSingle() * 80f;
            var profile = TerrainIslands.IslandProfile(land, pre, island, rise);
            Assert.True(profile <= land + Tolerance,
                $"island {island} at pre {pre} lifted land {land} to {profile} (rise {rise})");

            // Out at sea (no mainland share) the whole profile is the island's
            var open = TerrainIslands.IslandProfile(land, 1f, island, rise);
            Assert.True(open <= land + Tolerance, $"an open-sea island lifted land {land} to {open}");
            Assert.True(land <= WorldGenerationConfig.SeaLevel || open <= WorldGenerationConfig.SeaLevel + rise + Tolerance,
                $"an open-sea island over land {land} stands at {open}, past its budget {rise}");
            if (land - WorldGenerationConfig.SeaLevel > rise && open < land) capped++;
        }

        // Positive control: tall land under a small budget really was capped
        Assert.True(capped > 0, "no sample put land above its island's budget");
    }

    [Fact]
    public void AnOpenSeaIslandStandsNoHigherThanItsBudget()
    {
        TestContent.EnsureLoaded();
        try
        {
            var islands = 0;
            var highest = float.NegativeInfinity;
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                for (var x = -ScanHalfExtent; x <= ScanHalfExtent; x += ScanStride)
                for (var z = -ScanHalfExtent; z <= ScanHalfExtent; z += ScanStride)
                {
                    BiomeClassifier.FoldedOceanWeight(x, z, out var pre, out var island, out var rise);
                    if (pre < 1f || island <= 0f) continue;
                    var height = TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);
                    var above = height - WorldGenerationConfig.SeaLevel;
                    // The open sea's shelf (OceanShoreHeight) is the floor every island's rim lerps through
                    Assert.True(above <= MathF.Max(rise, WorldGenerationConfig.OceanShoreHeight) + Tolerance,
                        $"seed {seed} ({x}, {z}): island {island} stands {above} above the sea, budget {rise}");
                    if (height <= WorldGenerationConfig.SeaLevel) continue;
                    islands++;
                    highest = MathF.Max(highest, above);
                }
            }

            output.WriteLine($"{islands} open-sea island columns above the sea, highest {highest:0.0} above it");
            // Positive control: open-sea islands rise above the water at all
            Assert.True(islands > 0, "no open-sea island stands above the sea");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void AFartherOffshoreColumnNeverHoldsLessIslandOrALowerBudget()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            var rising = 0;
            for (var x = -ScanHalfExtent; x <= ScanHalfExtent; x += 37 * ScanStride)
            for (var z = -ScanHalfExtent; z <= ScanHalfExtent; z += 37 * ScanStride)
            foreach (var archipelago in new[] { 0f, 1f })
            {
                var weight = TerrainIslands.LandWeight(x, z, 1f, archipelago, 0f, out var rise);
                for (var k = 1; k <= 16; k++)
                {
                    var next = TerrainIslands.LandWeight(x, z, 1f, archipelago, k / 16f, out var nextRise);
                    Assert.True(next >= weight && nextRise >= rise,
                        $"({x}, {z}): offshore {k / 16f} lowered the island to {next} (from {weight}) or its budget to " +
                        $"{nextRise} (from {rise})");
                    if (next > weight && nextRise > rise) rising++;
                    weight = next;
                    rise = nextRise;
                }
            }

            // Positive control: moving offshore does raise some island and its budget
            Assert.True(rising > 0, "the offshore fade never raised any island");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void TheWaterOffACoastHoldsFewerAndLowerIslandsThanTheOpenSea()
    {
        TestContent.EnsureLoaded();
        try
        {
            int nearSea = 0, nearLand = 0, farSea = 0, farLand = 0;
            float nearHighest = 0f, farHighest = 0f;
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                for (var x = -ScanHalfExtent; x <= ScanHalfExtent; x += ScanStride)
                for (var z = -ScanHalfExtent; z <= ScanHalfExtent; z += ScanStride)
                {
                    var offshore = TerrainIslands.Offshore(BiomeClassifier.ContinentAt(x, z));
                    // Open sea only: closer in the mainland's own coast shoulder rises out of the water too
                    if (BiomeClassifier.PreIslandOceanWeight(x, z) < 1f) continue;
                    var near = offshore < 0.5f;
                    if (!near && offshore < 1f) continue;
                    var height = TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);
                    var land = height > WorldGenerationConfig.SeaLevel;
                    if (near)
                    {
                        nearSea++;
                        if (land) nearLand++;
                        if (land) nearHighest = MathF.Max(nearHighest, height);
                    }
                    else
                    {
                        farSea++;
                        if (land) farLand++;
                        if (land) farHighest = MathF.Max(farHighest, height);
                    }
                }
            }

            var nearShare = nearLand / (float)nearSea;
            var farShare = farLand / (float)farSea;
            output.WriteLine($"off the coast: {nearLand}/{nearSea} island columns, highest {nearHighest:0.0}; " +
                             $"open sea: {farLand}/{farSea}, highest {farHighest:0.0}");
            // Positive controls: both bands were sampled and the open sea holds islands
            Assert.True(nearSea > 0 && farSea > 0, "a band of the offshore fade went unsampled");
            Assert.True(farLand > 0, "the open sea holds no island land");
            Assert.True(nearShare < farShare,
                $"the water off a coast is {nearShare:P2} island, no less than the open sea's {farShare:P2}");
            Assert.True(nearHighest < farHighest,
                $"an island off a coast reaches {nearHighest}, no lower than the open sea's {farHighest}");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }
}
