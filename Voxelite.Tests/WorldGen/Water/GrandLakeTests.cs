using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Water.Grand;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>The grand lakes (<see cref="GrandLakes"/>): their water is held in, and their verdicts are pure.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GrandLakeTests : IDisposable
{
    public GrandLakeTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    // Half-cell steps each way from the origin that are searched for lakes (GrandLakeVerdict.TryRoll)
    private const int CellRange = 2;

    private static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = 4 };

    private static ((int X, int Z) Cell, GrandLakeSite Site)[] Lakes()
    {
        var cells = from x in Enumerable.Range(-CellRange, 2 * CellRange)
            from z in Enumerable.Range(-CellRange, 2 * CellRange)
            select (X: x, Z: z);
        var found = new ConcurrentBag<((int X, int Z) Cell, GrandLakeSite Site)>();
        Parallel.ForEach(cells, Threads, cell =>
        {
            if (GrandLakes.SiteAt(cell.X, cell.Z) is { } site) found.Add((cell, site));
        });
        Assert.NotEmpty(found);
        return [.. found.OrderBy(l => l.Site.Line.HalfLength).ThenBy(l => l.Cell)];
    }

    /// <summary>Every column beside a grand lake's water is water or ground at least as high, across
    /// the whole lake with its peninsulas, bays and islands.</summary>
    [Fact]
    public void NoLakeWaterStandsOverALowerOpenBank()
    {
        const int level = WorldGenerationConfig.SeaLevel;
        var site = Lakes()[0].Site;
        var reach = site.Line.HalfLength + GrandLakeConfig.FlankReach + site.MaxHalfWidth;
        int minX = (int)(site.Line.X - reach) >> Chunk.SizeShift, maxX = (int)(site.Line.X + reach) >> Chunk.SizeShift;
        int minZ = (int)(site.Line.Z - reach) >> Chunk.SizeShift, maxZ = (int)(site.Line.Z + reach) >> Chunk.SizeShift;
        var open = new ConcurrentBag<string>();
        var wet = 0;
        Parallel.For(minX, maxX + 1, Threads, cx =>
        {
            for (var cz = minZ; cz <= maxZ; cz++)
            {
                var (x0, z0) = (cx << Chunk.SizeShift, cz << Chunk.SizeShift);
                if (site.Line.Distance(x0, z0, out _) > site.MaxHalfWidth + GrandLakeConfig.FlankReach + 2 * Chunk.Size) continue;
                for (var x = x0; x < x0 + Chunk.Size; x++)
                for (var z = z0; z < z0 + Chunk.Size; z++)
                {
                    // The lake's own water and its guarded shore: a marsh pool farther off is another rule's
                    if (GrandLakes.Sample(x, z, out _, out var guard) <= 0f && guard <= 0f) continue;
                    if (!IsWater(x, z, level)) continue;
                    Interlocked.Increment(ref wet);
                    foreach (var (dx, dz) in (ReadOnlySpan<(int, int)>)[(1, 0), (-1, 0), (0, 1), (0, -1)])
                        if (TopAt(x + dx, z + dz) < level)
                            open.Add($"water at ({x}, {z}), only {TopAt(x + dx, z + dz)} at ({x + dx}, {z + dz})");
                }
            }
        });
        Assert.True(wet > 0);
        Assert.True(open.IsEmpty, $"{open.Count} open banks: {string.Join("; ", open.Take(5))}");
    }

    /// <summary>A lake's verdict and land are the same whichever cell or column is asked first, and follow the seed.</summary>
    [Fact]
    public void ALakeIsAPureFunctionOfPositionAndSeed()
    {
        var lakes = Lakes();
        var (cell, site) = lakes[0];
        List<int> Land(bool backward)
        {
            var points = Enumerable.Range(-300, 600).Select(i => (X: site.Line.X + i * 3f, Z: site.Line.Z + i % 37 * 9f)).ToArray();
            if (backward) Array.Reverse(points);
            var land = points.Select(p => BitConverter.SingleToInt32Bits(TerrainGenerator.LandHeight(p.X, p.Z, out CraggyColumn _))).ToList();
            if (backward) land.Reverse();
            return land;
        }

        var before = Land(backward: false);
        WorldSeed.Apply(WorldSeed.Default + 1, WorldGenProfile.Dynamic);
        Assert.NotEqual(site, GrandLakes.SiteAt(cell.X, cell.Z));
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.Equal(before, Land(backward: true));
        Assert.Equal(site, GrandLakes.SiteAt(cell.X, cell.Z));
    }

    /// <summary>No seed puts a grand lake on the clearing a new player spawns in.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheSpawnClearingStaysDry(int seed)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        Assert.False(GrandLakes.NearWater(0f, 0f, WorldGenerationConfig.DynamicReliefSpawnClearStart));
    }

    private static bool IsWater(int x, int z, int level)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var k = IndexOf(x, z);
        return column.WaterLevel[k] == level && column.Heights[k] < level;
    }

    // The ground, or the water over it
    private static int TopAt(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var k = IndexOf(x, z);
        return Math.Max(column.Heights[k], column.WaterLevel[k]);
    }

    private static int IndexOf(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
}
