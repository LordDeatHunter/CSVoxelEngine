using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Frost;
using VoxelEngine.WorldGen.Ranges;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Frost;

/// <summary>
/// The frozen wasteland's own land shape (<see cref="FrostTerrain"/>, <see cref="FrostCracks"/>): it lives only on the
/// Frozen climate of a Dynamic world, the spiky ranges and blocky massifs stand out of the plains, the massifs are
/// stepped, the cracks cut the plains but never open beside water, and all of it is a function of the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FrostTerrainTests : IDisposable
{
    private const int Seed = 1337;
    // A square of the seed's frozen strip, sampled for the zones and the cracks
    private const int RegionMinX = -2100, RegionMaxX = -1300, RegionMinZ = -1300, RegionMaxZ = 1500;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public FrostTerrainTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    private static float FrostAt(float x, float z, out Biome biome)
    {
        var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        biome = BiomeClassifier.WeightsForOcean(x, z, ocean, out _, out _, out _, out _, out _, out var frost);
        return frost;
    }

    [Fact]
    public void TheFrostShapeLivesOnlyOnFrozenLand()
    {
        int frozen = 0, shaped = 0;
        for (var x = -6000; x <= 6000; x += 48)
        for (var z = -6000; z <= 6000; z += 48)
        {
            var frost = FrostAt(x, z, out var biome);
            if (biome == Biome.Frozen) frozen++;
            if (frost <= 0f)
            {
                Assert.Equal(1234.5f, FrostTerrain.Apply(x, z, 1234.5f, frost, out var share, out var bare));
                Assert.Equal(0f, share);
                Assert.False(bare);
                continue;
            }
            shaped++;
            Assert.True(biome is Biome.Frozen or Biome.Ocean, $"frost weight {frost} on {biome} at ({x}, {z})");
        }
        _output.WriteLine($"frozen samples {frozen}, shaped {shaped}");
        Assert.True(shaped > 0 && frozen > 0, "the sweep never reached frozen land");

        WorldSeed.Apply(Seed, WorldGenProfile.Legacy);
        for (var x = RegionMinX; x <= RegionMaxX; x += 64)
        for (var z = RegionMinZ; z <= RegionMaxZ; z += 64)
            Assert.Equal(0f, FrostAt(x, z, out _));
    }

    [Fact]
    public void MountainZonesStandOutOfThePlainsAndTheMassifsAreStepped()
    {
        var plains = new ZoneStats();
        var spiky = new ZoneStats();
        var blocky = new ZoneStats();
        for (var x = RegionMinX; x <= RegionMaxX; x += 40)
        for (var z = RegionMinZ; z <= RegionMaxZ; z += 40)
        {
            // A craggy range or a foot shelf stands in any zone alike: the zones' own shape is measured off them
            if (FrostAt(x, z, out _) < 0.99f || RangeSites.IsNear(x, z, FootShelfConfig.NearBlocks)) continue;
            FrostTerrain.Zones(x, z, out var sp, out var bl);
            var stats = sp >= 0.99f ? spiky : bl >= 0.99f ? blocky : MathF.Max(sp, bl) <= 0.01f ? plains : null;
            stats?.Sample(x, z);
        }
        _output.WriteLine($"plains {plains}\nspiky {spiky}\nblocky {blocky}");
        Assert.True(plains.Windows > 20 && spiky.Windows > 20 && blocky.Windows > 20, "a zone was barely sampled");

        // Both mountain zones have far more local relief than the plains, and the spiky ranges the most
        Assert.True(spiky.MeanRelief > 2f * plains.MeanRelief, "the spiky ranges are no rougher than the plains");
        Assert.True(blocky.MeanRelief > 2f * plains.MeanRelief, "the blocky massifs are no rougher than the plains");
        Assert.True(spiky.MeanRelief > blocky.MeanRelief, "the spiky ranges are tamer than the massifs");
        // A massif is flat treads and sheer risers: more flat steps than a spiky slope and more sheer ones than the plains
        Assert.True(blocky.FlatShare > spiky.FlatShare, "the massifs have no flatter treads than the spiky ranges");
        Assert.True(blocky.SheerShare > plains.SheerShare, "the massifs have no sheer faces");
    }

    [Fact]
    public void CracksCutThePlainsButNeverOpenBesideWater()
    {
        const int r = FrostTerrainConfig.CrackWaterClearance;
        int open = 0, guarded = 0;
        var columns = new Dictionary<(int, int), ColumnData>();
        ColumnData Column(int x, int z)
        {
            var key = (x >> 4, z >> 4);
            if (!columns.TryGetValue(key, out var column)) columns[key] = column = ColumnCache.Get(key.Item1, key.Item2);
            return column;
        }

        // Columns of the raw network (before the water guard) on frozen land near the strip's sea and lakes
        for (var x = RegionMinX; x <= RegionMaxX; x += 3)
        for (var z = -300; z <= 300; z += 3)
        {
            if (FrostCracks.CutDepth(x, z, 1f, 1f) <= 0) continue;
            TerrainGenerator.CutDepthAt(x, z, out var crack);
            var wet = false;
            for (var dx = -r - 1; dx <= r + 1 && !wet; dx++)
            for (var dz = -r - 1; dz <= r + 1 && !wet; dz++)
                wet = WaterBodies.WaterLevelAt(x + dx, z + dz) != WaterBodies.NoWater;
            if (crack <= 0)
            {
                if (wet) guarded++;
                continue;
            }
            open++;
            // An open crack is cut into the generated heightmap and no water stands within the clearance
            var column = Column(x, z);
            var i = ((x & 15) << 4) | (z & 15);
            // (a funky column carries the top of the form standing over it as its height)
            var funky = column.Funky is not null && column.Funky.Solid[i] != UInt128.Zero;
            Assert.True(funky || column.Heights[i] < column.Bed[i], $"the crack at ({x}, {z}) is not in the heightmap");
            for (var dx = -r; dx <= r; dx++)
            for (var dz = -r; dz <= r; dz++)
            {
                var neighbor = Column(x + dx, z + dz);
                var level = neighbor.WaterLevel[(((x + dx) & 15) << 4) | ((z + dz) & 15)];
                Assert.True(level == TerrainGenerator.NoWater,
                    $"the crack at ({x}, {z}) opens beside water at ({x + dx}, {z + dz})");
            }
        }
        _output.WriteLine($"open crack columns {open}, network columns held shut beside water {guarded}");
        Assert.True(open > 50, "almost no crack opened on the frozen plains");
        Assert.True(guarded > 0, "the sample never met water, so the guard went untested");
    }

    [Fact]
    public void TheShapeAndTheCracksAreAFunctionOfTheSeed()
    {
        var points = new List<(int X, int Z)>();
        for (var x = RegionMinX; x <= RegionMaxX; x += 37)
        for (var z = RegionMinZ; z <= RegionMaxZ; z += 53)
            points.Add((x, z));
        var first = Sample(points);
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var other = Sample(points);
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        var again = Sample(points);

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
    }

    private static List<(float, int)> Sample(List<(int X, int Z)> points)
    {
        var values = new List<(float, int)>(points.Count);
        foreach (var (x, z) in points)
            values.Add((FrostTerrain.Apply(x, z, 20f, 1f, out _, out _), FrostCracks.CutDepth(x, z, 1f, 1f)));
        return values;
    }

    /// <summary>The land shape of one zone: the relief (max - min) of the land height over a window round each sample,
    /// and the shares of flat (at most 1) and sheer (at least 4) steps between neighboring columns in it.</summary>
    private sealed class ZoneStats
    {
        private const int Half = 16;
        private float _relief;
        private int _steps, _flat, _sheer;

        public int Windows { get; private set; }
        public float MeanRelief => Windows == 0 ? 0f : _relief / Windows;
        public float FlatShare => _steps == 0 ? 0f : (float)_flat / _steps;
        public float SheerShare => _steps == 0 ? 0f : (float)_sheer / _steps;

        public void Sample(int cx, int cz)
        {
            float min = float.MaxValue, max = float.MinValue;
            for (var x = cx - Half; x <= cx + Half; x += 4)
            for (var z = cz - Half; z <= cz + Half; z += 4)
            {
                var h = TerrainGenerator.ReliefLandHeight(x, z);
                min = MathF.Min(min, h);
                max = MathF.Max(max, h);
            }
            _relief += max - min;
            Windows++;
            for (var x = cx - Half; x < cx + Half; x++)
            {
                var step = Math.Abs((int)TerrainGenerator.ReliefLandHeight(x + 1, cz) - (int)TerrainGenerator.ReliefLandHeight(x, cz));
                _steps++;
                if (step <= 1) _flat++;
                if (step >= 4) _sheer++;
            }
        }

        public override string ToString() =>
            $"windows {Windows}, relief {MeanRelief:F1}, flat {FlatShare:P0}, sheer {SheerShare:P0}";
    }
}
