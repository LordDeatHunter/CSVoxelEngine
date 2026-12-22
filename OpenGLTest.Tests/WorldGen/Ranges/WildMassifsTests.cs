using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>
/// The wild massifs' rules (<see cref="WildMassifs"/>): absent on Legacy worlds and in the spawn clearing; the exact
/// identity off every massif; never over the sea; standing in several biomes; horns that rise far over their foothills
/// within a short distance on a concave (steep-topped) profile; a tarn walled in on every side; and a pure function of
/// position and seed whatever order columns are asked in.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WildMassifsTests
{
    private const int CellSpan = 14;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<WildMassifSite> Sites()
    {
        var sites = new List<WildMassifSite>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (WildMassifs.SiteAt(gx, gz) is { } site) sites.Add(site);
        return sites;
    }

    [Fact]
    public void ThereIsNoMassifOnLegacyOrInTheSpawnClearing()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -9000; x <= 9000; x += 53)
            for (var z = -9000; z <= 9000; z += 59)
                Assert.Equal(0f, WildMassifs.Sample(x, z).Fade);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var clear = WorldGenerationConfig.DynamicReliefSpawnClearEnd;
            for (var x = -clear; x <= clear; x += 7)
            for (var z = -clear; z <= clear; z += 7)
            {
                if (x * x + z * z > clear * clear) continue;
                Assert.Equal(0f, WildMassifs.Sample(x, z).Fade);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ApplyIsTheIdentityOffEveryMassif()
    {
        WithDynamic(() =>
        {
            var random = new Random(23);
            var covered = 0;
            foreach (var site in Sites())
            for (var i = 0; i < 400; i++)
            {
                // Columns round each massif, inside and past its reach
                var angle = random.NextSingle() * MathF.Tau;
                var distance = site.Reach * 1.3f * random.NextSingle();
                var x = site.CenterX + MathF.Cos(angle) * distance;
                var z = site.CenterZ + MathF.Sin(angle) * distance;
                var land = -20f + 200f * random.NextSingle();
                var column = WildMassifs.Sample(x, z);
                var applied = column.Apply(land);
                if (column.Fade > 0f)
                {
                    covered++;
                    continue;
                }
                Assert.Equal(BitConverter.SingleToInt32Bits(land), BitConverter.SingleToInt32Bits(applied));
            }
            Assert.True(covered > 0);
        });
    }

    [Fact]
    public void NoMassifReachesTheSea()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites())
            for (var x = site.CenterX - site.Reach; x <= site.CenterX + site.Reach; x += 8f)
            for (var z = site.CenterZ - site.Reach; z <= site.CenterZ + site.Reach; z += 8f)
            {
                if (WildMassifs.Sample(x, z).Fade <= 0f) continue;
                BiomeClassifier.BiomeWeights(x, z, out var ocean, out _);
                Assert.Equal(0f, ocean);
            }
        });
    }

    [Fact]
    public void MassifsStandInSeveralBiomes()
    {
        WithDynamic(() =>
        {
            var biomes = Sites().Select(s => TerrainGenerator.BiomeAt(s.CenterX, s.CenterZ)).Distinct().ToList();
            // Biome independent: at least one cold and one hot massif among several kinds of land
            Assert.True(biomes.Count >= 3);
            Assert.Contains(biomes, b => b is Biome.Frozen or Biome.Taiga);
            Assert.Contains(biomes, b => b is Biome.Desert or Biome.Savanna or Biome.Jungle);
        });
    }

    [Fact]
    public void HornsRiseFarOverTheirFoothillsWithinAShortDistance()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites())
            foreach (var horn in site.Horns)
            {
                // The tip moves with the footprint's warp, so it is the highest land near the horn's center
                var tip = float.MinValue;
                for (var dx = -8; dx <= 8; dx += 2)
                for (var dz = -8; dz <= 8; dz += 2)
                    tip = MathF.Max(tip, TerrainGenerator.LandHeight(horn.X + dx, horn.Z + dz, out _, out _, out _, out _));
                // The foothills on the open side: a horn of a chain stands partly on its neighbors' flanks
                var foot = float.MaxValue;
                var run = 0.6f * horn.Radius;
                for (var k = 0; k < TerrainSites.RimPoints; k++)
                {
                    TerrainSites.RimPoint(horn.X, horn.Z, run, k, out var x, out var z);
                    foot = MathF.Min(foot, TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _));
                }
                // Most of the horn's height is gained over a run shorter than that height: a mean grade past 45 degrees
                Assert.True(tip - foot >= 0.5f * horn.Height, $"horn at {horn.X},{horn.Z}: {tip} over {foot}");
                Assert.True((tip - foot) / run >= 1f, $"horn at {horn.X},{horn.Z}: grade {(tip - foot) / run}");
            }
        });
    }

    [Fact]
    public void HornProfilesAreConcave()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites())
            foreach (var horn in site.Horns)
            {
                // Mean rise at a third and two thirds of the outline: the upper third drops more than the middle one
                var top = Rise(site, horn.X, horn.Z);
                var third = 0f;
                var twoThirds = 0f;
                for (var k = 0; k < TerrainSites.RimPoints; k++)
                {
                    var angle = k * MathF.Tau / TerrainSites.RimPoints;
                    var dx = MathF.Cos(angle);
                    var dz = MathF.Sin(angle);
                    var radius = horn.Radius * horn.Outline.Factor(dx, dz);
                    third += Rise(site, horn.X + dx * radius / 3f, horn.Z + dz * radius / 3f);
                    twoThirds += Rise(site, horn.X + dx * radius * 2f / 3f, horn.Z + dz * radius * 2f / 3f);
                }
                third /= TerrainSites.RimPoints;
                twoThirds /= TerrainSites.RimPoints;
                Assert.True(top - third > third - twoThirds, $"horn at {horn.X},{horn.Z}: {top}, {third}, {twoThirds}");
            }
        });
    }

    private static float Rise(WildMassifSite site, float x, float z) => WildMassifs.Sample(x, z).Target - site.BaseHeight;

    [Fact]
    public void ATarnIsWalledInOnEverySide()
    {
        WithDynamic(() =>
        {
            var tarns = 0;
            foreach (var site in Sites())
            {
                if (site.Tarn is not { } tarn) continue;
                tarns++;
                var reach = (int)(tarn.Radius * (1f + WildMassifConfig.TarnLobing)) + 2;
                var wet = 0;
                for (var x = (int)tarn.X - reach; x <= (int)tarn.X + reach; x++)
                for (var z = (int)tarn.Z - reach; z <= (int)tarn.Z + reach; z++)
                {
                    if (!WildMassifs.TarnAt(x, z, out var surface, out var water) || !water) continue;
                    wet++;
                    Assert.True(Height(x, z) < surface);
                    foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
                    {
                        if (WildMassifs.TarnAt(nx, nz, out _, out var neighborWet) && neighborWet) continue;
                        Assert.True(Height(nx, nz) >= surface, $"tarn {tarn.X},{tarn.Z} leaks at {nx},{nz}");
                    }
                }
                Assert.True(wet > 0);
            }
            Assert.True(tarns > 0);
        });
    }

    private static int Height(int x, int z) => (int)TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);

    [Fact]
    public void ColumnsArePureWhateverTheOrder()
    {
        WithDynamic(() =>
        {
            var points = new List<(float X, float Z)>();
            var random = new Random(5);
            foreach (var site in Sites())
                for (var i = 0; i < 60; i++)
                    points.Add((site.CenterX + (random.NextSingle() - 0.5f) * 2f * site.Reach,
                        site.CenterZ + (random.NextSingle() - 0.5f) * 2f * site.Reach));
            var first = points.Select(p => WildMassifs.Sample(p.X, p.Z)).ToArray();

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = points.Count - 1; i >= 0; i--)
            {
                var again = WildMassifs.Sample(points[i].X, points[i].Z);
                Assert.Equal(BitConverter.SingleToInt32Bits(first[i].Target), BitConverter.SingleToInt32Bits(again.Target));
                Assert.Equal(BitConverter.SingleToInt32Bits(first[i].Fade), BitConverter.SingleToInt32Bits(again.Fade));
                Assert.Equal(first[i].Bare, again.Bare);
            }
        });
    }
}
