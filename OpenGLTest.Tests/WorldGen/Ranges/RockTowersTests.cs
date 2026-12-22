using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>
/// The rock towers' rules (<see cref="RockTowers"/>): absent on Legacy worlds and in the spawn clearing; the exact
/// identity off every tower; standing only on firm land; rising abruptly (sheer walls, not slopes) with bare faces
/// and a green karst top; a pure function of position and seed whatever order columns are asked in; and present.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RockTowersTests
{
    private const int CellSpan = 24;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<RockTowerSite> Sites()
    {
        var sites = new List<RockTowerSite>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (RockTowers.SiteAt(gx, gz) is { } site) sites.Add(site);
        return sites;
    }

    [Fact]
    public void ThereIsNoTowerOnLegacyOrInTheSpawnClearing()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -6000; x <= 6000; x += 37)
            for (var z = -6000; z <= 6000; z += 41)
                Assert.Equal(0f, RockTowers.Sample(x, z, out _, out _));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var clear = WorldGenerationConfig.DynamicReliefSpawnClearEnd;
            for (var x = -clear; x <= clear; x += 7)
            for (var z = -clear; z <= clear; z += 7)
            {
                if (x * x + z * z > clear * clear) continue;
                Assert.Equal(0f, RockTowers.Sample(x, z, out _, out _));
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ApplyIsTheIdentityOffEveryTowerAndNeverLowersLand()
    {
        WithDynamic(() =>
        {
            var random = new Random(11);
            for (var i = 0; i < 40000; i++)
            {
                var x = random.Next(-8000, 8000);
                var z = random.Next(-8000, 8000);
                var land = -20f + 160f * random.NextSingle();
                var raised = RockTowers.Apply(x, z, land, out var bare);
                if (RockTowers.Sample(x, z, out _, out _) > 0f)
                {
                    Assert.True(raised > land);
                    continue;
                }
                Assert.Equal(BitConverter.SingleToInt32Bits(land), BitConverter.SingleToInt32Bits(raised));
                Assert.False(bare);
            }
        });
    }

    [Fact]
    public void TowersStandOnFirmLandAndBothKindsOccur()
    {
        WithDynamic(() =>
        {
            var sites = Sites();
            Assert.Contains(sites, s => s.Kind == RockTowerKind.Dolomite);
            Assert.Contains(sites, s => s.Kind == RockTowerKind.Karst);
            foreach (var site in sites)
            {
                var biome = BiomeClassifier.BiomeWeights(site.CenterX, site.CenterZ, out var ocean, out var desert);
                Assert.Equal(0f, ocean);
                Assert.Equal(0f, desert);
                Assert.NotEqual(Biome.Charred, biome);
            }
        });
    }

    [Fact]
    public void ATowerRisesAbruptlyWithBareWallsAndAGreenKarstTop()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites())
            {
                var lobe = site.Lobes[0];
                var rise = RockTowers.Sample(lobe.CenterX, lobe.CenterZ, out var topBare, out _);
                Assert.True(rise > 0f);
                if (site.Kind == RockTowerKind.Karst) Assert.False(topBare);

                // Walk out from the center: somewhere the land drops by a large share of the tower's rise between two
                // neighboring columns, and that wall column is bare rock
                var steepest = 0f;
                var wallBare = false;
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var previous = rise;
                    for (var step = 1; step <= site.Reach; step++)
                    {
                        var x = lobe.CenterX + dx * step;
                        var z = lobe.CenterZ + dz * step;
                        var here = RockTowers.Sample(x, z, out var bare, out _);
                        var drop = previous - here;
                        if (drop > steepest)
                        {
                            steepest = drop;
                            wallBare = RockTowers.Sample(x - dx, z - dz, out var inner, out _) > 0f && (inner || bare);
                        }
                        previous = here;
                    }
                }
                Assert.True(steepest >= rise / 6f, $"tower at ({site.CenterX}, {site.CenterZ}) has no sheer wall");
                Assert.True(wallBare, $"tower at ({site.CenterX}, {site.CenterZ}) has a grassy wall");
            }
        });
    }

    [Fact]
    public void SamplesDoNotDependOnTheOrderColumnsAreAskedIn()
    {
        WithDynamic(() =>
        {
            var site = Sites().Find(s => s.Kind == RockTowerKind.Dolomite)!;
            var points = new List<(float X, float Z)>();
            for (var dx = -120; dx <= 120; dx += 3)
            for (var dz = -120; dz <= 120; dz += 5)
                points.Add((site.CenterX + dx, site.CenterZ + dz));

            var forward = new float[points.Count];
            for (var i = 0; i < points.Count; i++)
                forward[i] = RockTowers.Sample(points[i].X, points[i].Z, out _, out _);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = points.Count - 1; i >= 0; i--)
                Assert.Equal(forward[i], RockTowers.Sample(points[i].X, points[i].Z, out _, out _));
        });
    }
}
