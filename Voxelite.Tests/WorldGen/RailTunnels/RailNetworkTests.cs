using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Railway;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.RailTunnels;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.RailTunnels;

/// <summary>The old railways' network rules, over the cells round the origin (Dynamic, the profile that builds
/// them).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RailNetworkTests : IDisposable
{
    private const int Rings = 5;

    private readonly ITestOutputHelper _output;

    public RailNetworkTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static IEnumerable<(int X, int Z)> Cells(int rings = Rings)
    {
        for (var x = -rings; x <= rings; x++)
        for (var z = -rings; z <= rings; z++)
            yield return (x, z);
    }

    [Fact]
    public void ALinkIsTheSameFromBothEndsAndEveryBuiltStationHasALine()
    {
        var built = 0;
        foreach (var (x, z) in Cells())
        {
            var has = RailNodes.TryGetStation(x, z, out var station, out var links);
            for (var k = 0; k < RailNodes.Neighbors.Length; k++)
            {
                var (dx, dz) = RailNodes.Neighbors[k];
                Assert.Equal(RailNodes.Linked(x, z, x + dx, z + dz), RailNodes.Linked(x + dx, z + dz, x, z));
                var back = RailNodes.TryGetStation(x + dx, z + dz, out _, out var other) ? other : 0;
                Assert.Equal((links & (1 << k)) != 0, (back & (1 << ((k + 2) & 3))) != 0);
            }
            if (!has) continue;
            built++;
            Assert.True(links != 0);
            Assert.Equal((x, z), (station.CellX, station.CellZ));
        }
        Assert.True(built > 0, "no station near the origin");
    }

    [Fact]
    public void TheSpansOfEveryColumnJoinIntoUnbrokenTrackAndKeepTheLimits()
    {
        // Lay the region's columns in a shuffled order, as chunks load in any order
        var columns = new List<(int X, int Z)>();
        const int reach = (Rings - 1) << (OutpostConfig.CellShift - Chunk.SizeShift);
        for (var x = -reach; x < reach; x++)
        for (var z = -reach; z < reach; z++)
            columns.Add((x, z));
        var random = new Random(7);
        columns = columns.OrderBy(_ => random.Next()).ToList();
        var graph = new TrackGraph();
        var generation = new TrackGeneration(graph, new VoxelEngine.Railway.Carts.CartManager(mirror: false));
        var spans = 0;
        foreach (var (x, z) in columns)
        {
            var laid = RailTrackLayout.SpansAt(x, z);
            spans += laid.Count;
            generation.LayColumn(laid);
        }
        Assert.True(spans > 0, "no track near the origin");

        // Every span ends at a node shared with the next, apart from where a span is missing, a station's spare port or
        // a terminus's buffer: so a node holding only one side's spans lies at one of those
        // (a line is keyed by the cell it starts in, so one from a ring outside the interior reaches into it too)
        var expectedEnds = new HashSet<(int, int, int)>();
        foreach (var (cx, cz) in Cells(Rings - 1))
        {
            if (!RailNodes.TryGetStation(cx, cz, out var station, out var links)) continue;
            foreach (var span in StationLayout.Spans(station, links))
            {
                expectedEnds.Add(Key(span.Start));
                expectedEnds.Add(Key(span.End));
            }
            for (var dir = 0; dir < 2; dir++)
            {
                if ((links & (1 << dir)) == 0 || RailLinks.Of((cx, cz, dir)) is not { } link) continue;
                for (var k = 0; k < link.Spans.Length; k++)
                {
                    if (!link.Missing[k]) continue;
                    expectedEnds.Add(Key(link.Spans[k].Start));
                    expectedEnds.Add(Key(link.Spans[k].End));
                }
            }
        }
        var limits = TrackLimits.Current;
        var interior = (Rings - 2) << OutpostConfig.CellShift;
        foreach (var span in graph.Spans.Values)
        {
            Assert.True(span.Length <= limits.MaxSpanBlocks, $"a generated span is {span.Length:0.0} blocks long");
            Assert.True(span.Curve.MinRadius() >= limits.MinRadiusBlocks, $"a generated span turns too sharply: radius {span.Curve.MinRadius():0.0} from {span.Curve.Start} to {span.Curve.End}");
            Assert.True(span.Curve.MaxGrade() <= RailTunnelConfig.MaxGrade + 0.02f, $"a generated span climbs {span.Curve.MaxGrade():0.00}");
        }
        foreach (var node in graph.Nodes.Values)
        {
            if (Math.Abs(node.Position.X) > interior || Math.Abs(node.Position.Z) > interior) continue;
            if (node.Plus.Count > 0 && node.Minus.Count > 0) continue;
            Assert.True(expectedEnds.Contains(Key(node.Position)),
                $"the track breaks off at ({node.Position.X:0.0}, {node.Position.Y:0.0}, {node.Position.Z:0.0})");
        }
    }

    private static (int, int, int) Key(System.Numerics.Vector3 p) =>
        ((int)MathF.Round(p.X * 10f), (int)MathF.Round(p.Y * 10f), (int)MathF.Round(p.Z * 10f));
}
