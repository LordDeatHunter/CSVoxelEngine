using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Water;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>
/// The winding lakes (<see cref="WindingLakes"/>) and the irregular rivers (<see cref="RiverShape"/>) of a Dynamic world:
/// a winding lake's water stands at the sea level behind banks that hold it, no pond or great lake shares its ground, its
/// carve only lowers land past the water, its islets stand dry, and a Legacy world and the spawn keep their bits. A wide
/// river's braid islands stand dry over its water.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WindingLakeTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public WindingLakeTests(ITestOutputHelper output)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        _output = output;
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int CellRadius = 3;

    private List<WindingLakeSite> Sites()
    {
        var sites = new List<WindingLakeSite>();
        for (var gx = -CellRadius; gx < CellRadius; gx++)
        for (var gz = -CellRadius; gz < CellRadius; gz++)
        {
            var site = WindingLakes.SiteAt(gx, gz);
            if (!site.Exists) continue;
            sites.Add(site);
            var m = site.Main;
            _output.WriteLine($"cell ({gx},{gz}) center ({m.X:F0},{m.Z:F0}) dir ({m.DirX:F2},{m.DirZ:F2}) "
                              + $"half length {m.HalfLength:F0} half width {m.HalfWidth:F0} arms {site.Arm0.Exists},{site.Arm1.Exists}");
        }
        Assert.True(sites.Count > 0, "no winding lake in the scanned cells");
        return sites;
    }

    // Points along a site's main reach, every `step` blocks
    private static IEnumerable<(int X, int Z)> LinePoints(WindingLakeSite site, float step)
    {
        var m = site.Main;
        for (var u = -m.HalfLength * 0.9f; u <= m.HalfLength * 0.9f; u += step)
        {
            var (x, z) = m.PointAt(u);
            yield return ((int)MathF.Floor(x), (int)MathF.Floor(z));
        }
    }

    [Fact]
    public void AWindingLakeHoldsSeaLevelWaterBehindItsBanks()
    {
        var water = 0;
        var leaks = 0;
        foreach (var site in Sites())
        foreach (var (px, pz) in LinePoints(site, 96f))
        for (var x = px - 48; x < px + 48; x++)
        for (var z = pz - 48; z < pz + 48; z++)
        {
            if (WindingLakes.Sample(x, z, out _, out _) <= 0f) continue;
            var level = Level(x, z);
            if (Bed(x, z) >= level) continue;
            water++;
            Assert.Equal(WorldGenerationConfig.SeaLevel, level);
            foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
            {
                var neighborLevel = Level(nx, nz);
                if (neighborLevel == level || Bed(nx, nz) < neighborLevel) continue;
                if (Height(nx, nz) >= level) continue;
                leaks++;
                if (leaks <= 10) _output.WriteLine($"leak from ({x},{z}) into ({nx},{nz}) height {Height(nx, nz)}");
            }
        }

        Assert.True(water > 0, "no winding-lake water column in the scanned windows");
        Assert.Equal(0, leaks);
    }

    [Fact]
    public void NoPondOrGreatLakeSharesAWindingLakesGround()
    {
        var checkedColumns = 0;
        foreach (var site in Sites())
        foreach (var (x, z) in LinePoints(site, 24f))
        {
            checkedColumns++;
            Assert.Equal(0f, WaterBodies.LakeSample(x, z, out _, out _));
            Assert.Equal(0f, GreatLakes.Sample(x, z, out _, out _, out _, out _, out _, out _, out _));
        }
        Assert.True(checkedColumns > 0);
    }

    [Fact]
    public void TheCarveOnlyLowersLandPastTheWaterAndKeepsABank()
    {
        var flank = 0;
        foreach (var site in Sites())
        foreach (var (px, pz) in LinePoints(site, 64f))
        for (var o = -160; o <= 160; o += 7)
        {
            int x = px + o, z = pz + o / 2;
            if (WindingLakes.Sample(x, z, out _, out _) > 0f) continue;
            foreach (var land in new[] { -6f, 0.5f, 3f, 40f, 150f })
            {
                var carved = WindingLakes.Carve(x, z, land);
                Assert.True(carved <= land, $"the flank at ({x},{z}) raised {land} to {carved}");
                Assert.True(carved >= MathF.Min(land, WorldGenerationConfig.SeaLevel + 1f),
                    $"the flank at ({x},{z}) cut {land} under its bank to {carved}");
                if (carved < land) flank++;
            }
        }
        Assert.True(flank > 0, "no flank column was cut");
    }

    [Fact]
    public void TheFlankClearsTheHighestLandWithinItsReach()
    {
        // Past the flank's reach the carve stops; the flank must already stand over any land there, or the cut would end
        // in a step. Measured on a site's own columns: the carve of the highest land is the land itself at the reach
        var cut = 0;
        foreach (var site in Sites())
        foreach (var (px, pz) in LinePoints(site, 64f))
        for (var o = 0; o <= 400; o += 3)
        {
            int x = px + o, z = pz;
            const float ceiling = WorldGenerationConfig.DynamicReliefCeilingHeight;
            var carved = WindingLakes.Carve(x, z, ceiling);
            if (carved < ceiling) cut++;
            var next = WindingLakes.Carve(x + 1, z, ceiling);
            if (carved >= ceiling) continue;
            // Only the flank: the bowl under the water meets its shore in a drop
            if (WindingLakes.Sample(x, z, out _, out _) > 0f || WindingLakes.Sample(x + 1, z, out _, out _) > 0f) continue;
            // A continuous flank: a block outward never climbs more than a few times the steepest the curve reaches (the
            // bays move the water's edge, so the distance past it can change faster than a block per block)
            Assert.True(next - carved <= 3f * (BigWaterConfig.WindingLakeFlankSlope
                                              + 2f * BigWaterConfig.WindingLakeFlankCurve * BigWaterConfig.WindingLakeFlankReach),
                $"the flank steps from {carved} to {next} at ({x},{z})");
        }
        Assert.True(cut > 0, "no flank column cut the ceiling");
    }

    [Fact]
    public void ALegacyWorldAndTheSpawnKeepTheirLand()
    {
        for (var x = -6000; x < 6000; x += 113)
        for (var z = -6000; z < 6000; z += 113)
        {
            if (x * x + z * z >= BigWaterConfig.WindingLakeSpawnClear * BigWaterConfig.WindingLakeSpawnClear) continue;
            Assert.Equal(37.25f, WindingLakes.Carve(x, z, 37.25f));
        }

        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var x = -6000; x < 6000; x += 113)
        for (var z = -6000; z < 6000; z += 113)
        {
            Assert.Equal(37.25f, WindingLakes.Carve(x, z, 37.25f));
            Assert.Equal(0f, WindingLakes.Sample(x, z, out _, out _));
            Assert.Equal(1f, RiverShape.WidthScale(x, z));
            Assert.Equal(1f, RiverShape.DepthScale(x, z));
            float wx = x, wz = z;
            RiverShape.Meander(x, z, ref wx, ref wz);
            Assert.Equal((float)x, wx);
            Assert.Equal((float)z, wz);
        }
    }

    [Fact]
    public void AnIsletStandsDryOverItsLake()
    {
        var islets = 0;
        foreach (var site in Sites())
        foreach (var (px, pz) in LinePoints(site, 32f))
        for (var x = px - 16; x < px + 16; x += 2)
        for (var z = pz - 16; z < pz + 16; z += 2)
        {
            if (WindingLakes.Sample(x, z, out var floor, out _) <= 0f || floor <= WorldGenerationConfig.SeaLevel) continue;
            // The sea's own coast shaping owns an ocean column; an islet is land
            if (!OnLand(x, z)) continue;
            islets++;
            Assert.True(Height(x, z) > WorldGenerationConfig.SeaLevel, $"the islet at ({x},{z}) is under its lake");
        }
        Assert.True(islets > 0, "no islet in the scanned lakes");
    }

    [Fact]
    public void ABraidIslandStandsDryOverItsRiver()
    {
        var braids = 0;
        for (var x = -6000; x < 6000; x += 7)
        for (var z = -6000; z < 6000; z += 61)
        {
            if (BigRivers.BedDepth(x, z) >= -0.5f || WaterBodies.RiverWeight(x, z) < 0.9f || !OnLand(x, z)) continue;
            // An island sinks where its river opens into the sea
            var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
            if (RiverMouth.Share(ocean) > 0f) continue;
            var level = Level(x, z);
            if (level == WaterBodies.NoWater || level != HighRivers.LevelAt(x, z)) continue;
            braids++;
            Assert.True(Height(x, z) >= level, $"the braid island at ({x},{z}) is under its river");
            if (braids >= 40) return;
        }
        Assert.True(braids > 0, "no braid island in the scan");
    }

    private static bool OnLand(int x, int z) =>
        WaterBodies.CanHoldSurfaceWater(BiomeClassifier.BiomeWeights(x, z, out _, out _));

    private static int Index(int x, int z) => ((x & 15) << 4) | (z & 15);
    private static int Height(int x, int z) => ColumnCache.Get(x >> 4, z >> 4).Heights[Index(x, z)];
    private static int Bed(int x, int z) => ColumnCache.Get(x >> 4, z >> 4).Bed[Index(x, z)];
    private static int Level(int x, int z) => ColumnCache.Get(x >> 4, z >> 4).WaterLevel[Index(x, z)];
}
