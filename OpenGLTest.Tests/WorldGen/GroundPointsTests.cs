using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// The ground of a single column (<see cref="GroundPoints"/>) is the ground of its generated chunk column, whatever
/// shapes the land there: a verdict read from the point and one read from the column must never differ, or a site would
/// stand in one chunk and not in the next. Every point is asked before its column exists, so the answer is the point's own.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GroundPointsTests : IDisposable
{
    public GroundPointsTests() => TestContent.EnsureLoaded();

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Theory]
    [InlineData(1337, WorldGenProfile.Dynamic)]
    [InlineData(90210, WorldGenProfile.Dynamic)]
    [InlineData(1337, WorldGenProfile.Legacy)]
    public void ScatteredPointsAnswerWhatTheirColumnsHold(int seed, WorldGenProfile profile)
    {
        WorldSeed.Apply(seed, profile);
        var random = new Random(seed);
        var points = new List<(int X, int Z)>();
        for (var i = 0; i < 1200; i++) points.Add((random.Next(-30000, 30000), random.Next(-30000, 30000)));
        AssertMatchColumns(points);
    }

    [Fact]
    public void PointsWhereWaterfallsAndSinkholesCutTheLandAnswerWhatTheirColumnsHold()
    {
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
        var points = new List<(int X, int Z)>();
        // The slots and rims of the falls round the origin
        foreach (var fall in WaterfallSites.SitesMeeting(-3000, -3000, 3000, 3000))
        {
            Assert.True(fall.Level >= WorldGenerationConfig.SeaLevel, "a waterfall's water stands under the sea");
            for (var along = -12; along <= 24; along += 4)
            for (var across = -fall.Width; across <= fall.Width; across += 2)
                points.Add(fall.At(along, across));
            if (points.Count > 400) break;
        }
        Assert.NotEmpty(points);
        var falls = points.Count;
        for (var x = -9000; x < 9000 && points.Count < falls + 200; x += 5)
        for (var z = -9000; z < 9000 && points.Count < falls + 200; z += 61)
            if (DesertSinkholes.MayLower(x, z)) points.Add((x, z));
        Assert.True(points.Count > falls, "no sinkhole in reach of the test");
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
        AssertMatchColumns(points);
    }

    private static void AssertMatchColumns(List<(int X, int Z)> points)
    {
        // The cover tests go first: they too must be right with nothing known yet
        var rows = new[] { -260, -120, -40, 0, 40, 62, 64, 70, 90, 140 };
        var atLeast = points.ConvertAll(p => Array.ConvertAll(rows, y => GroundPoints.IsAtLeast(p.X, p.Z, y)));
        var heights = points.ConvertAll(p => GroundPoints.HeightAt(p.X, p.Z));
        for (var i = 0; i < points.Count; i++)
        {
            var (x, z) = points[i];
            var column = ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var height = column[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
            Assert.True(height == heights[i], $"({x}, {z}): the point says {heights[i]}, its column {height}");
            for (var r = 0; r < rows.Length; r++)
                Assert.True(height >= rows[r] == atLeast[i][r], $"({x}, {z}), row {rows[r]}: said {atLeast[i][r]}, the ground is {height}");
            Assert.True(GroundPoints.IsAtLeast(x, z, height) && !GroundPoints.IsAtLeast(x, z, height + 1));
        }
    }
}
