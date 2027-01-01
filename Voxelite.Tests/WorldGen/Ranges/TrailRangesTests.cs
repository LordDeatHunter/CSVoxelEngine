using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>The trailed ranges' rules (<see cref="TrailRanges"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TrailRangesTests
{
    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<TrailRangeSite> Sites(TrailRangeLattice lattice, int span = 5)
    {
        var sites = new List<TrailRangeSite>();
        for (var gx = -span; gx < span; gx++)
        for (var gz = -span; gz < span; gz++)
            if (lattice.SiteAt(gx, gz) is { } site) sites.Add(site);
        Assert.NotEmpty(sites);
        return sites.OrderBy(s => s.Body.X * s.Body.X + s.Body.Z * s.Body.Z).ToList();
    }

    // Two great ranges and three of the others
    private static List<TrailRangeSite> SomeSites() =>
        Sites(TrailRanges.Great).Take(2).Concat(Sites(TrailRanges.Mid).Take(3)).ToList();

    private static CraggyColumn At(float x, float z) => TrailRanges.Sample(x, z, ClimateAt(x, z));

    private static CraggyClimate ClimateAt(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        ocean = MathF.Max(ocean, BiomeClassifier.PreIslandOceanWeight(x, z));
        return new CraggyClimate(ocean, desert, BiomeClassifier.WetlandWeight(x, z, ocean), biome);
    }

    [Fact]
    public void ARangeIsTheSameWhateverOrderItIsAskedIn()
    {
        WithDynamic(() =>
        {
            var columns = SomeSites().SelectMany(s =>
                from dx in Enumerable.Range(-12, 25)
                from dz in Enumerable.Range(-12, 25)
                select (X: s.Body.X + dx * 29f, Z: s.Body.Z + dz * 29f)).ToList();
            var forward = columns.Select(c => At(c.X, c.Z)).ToList();
            Assert.Contains(forward, c => c.Exists);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = columns.Count - 1; i >= 0; i--)
                Assert.Equal(forward[i], At(columns[i].X, columns[i].Z));
        });
    }
}
