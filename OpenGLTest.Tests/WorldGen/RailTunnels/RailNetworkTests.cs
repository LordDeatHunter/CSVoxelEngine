using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Railway;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.RailTunnels;
using VoxelEngine.WorldGen.Structures.Dungeons;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.RailTunnels;

/// <summary>
/// The old railways' network rules, over the cells round the origin (Dynamic, the profile that builds them): a link is
/// the same from both ends, every built station has a line, an outpost that rolled a station really has one and one
/// whose station could reach no neighbor holds its waystone instead, the spans every chunk column lays join into
/// unbroken track wherever no span is missing, and each span keeps the track's limits and the line's grade. Prints how
/// far the nearest line lies from spawn and how long the systems are over several seeds.
/// </summary>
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
    public void AnOutpostThatRolledAStationHasOneOrElseItsWaystone()
    {
        int stations = 0, waystones = 0, demoted = 0, none = 0;
        foreach (var (x, z) in Cells(8))
        {
            if (!OutpostSites.TryGetSite(x, z, out var site)) continue;
            var lead = RailNodes.LeadOf(site);
            switch (lead)
            {
                case OutpostLead.Station:
                    stations++;
                    Assert.Equal(OutpostLead.Station, site.Lead);
                    Assert.True(RailNodes.TryGetStation(x, z, out var station, out var links), "an outpost's station is not built");
                    Assert.Same(site, station.Outpost);
                    var forced = RailNodes.ForcedOf(x, z);
                    Assert.True((links & (1 << forced)) != 0, "an outpost's station lacks the line it always gets");
                    // It stands past the end of one of the outpost's galleries, its platform's floor the hall's
                    var gallery = site.Galleries[station.Gallery];
                    var (endX, endZ) = gallery.Column(site.CenterX, site.CenterZ, gallery.End + 1, 0);
                    Assert.Equal((endX, endZ), station.Column(0, -StationLayout.HalfDepth));
                    Assert.Equal(site.FloorY, station.BedY + 1);
                    break;
                case OutpostLead.Waystone:
                    waystones++;
                    if (site.Lead == OutpostLead.Station) demoted++;
                    Assert.NotNull(OutpostStamp.ShrineOf(site));
                    Assert.True(!RailNodes.TryGetStation(x, z, out var lone, out _) || lone.Outpost == null);
                    break;
                default:
                    none++;
                    Assert.Equal(OutpostLead.None, site.Lead);
                    break;
            }
        }
        _output.WriteLine($"outposts: {stations} lead to a station, {waystones} hold a waystone ({demoted} of them a "
                          + $"station roll that reached no neighbor), {none} lead nowhere");
        Assert.True(stations > 0 && waystones > 0, "the outposts round the origin lead nowhere");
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

    [Fact]
    public void NoStationOrLineCutsIntoADungeon()
    {
        int points = 0, near = 0;
        foreach (var seed in new[] { WorldSeed.Default, 1, 2 })
        {
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            foreach (var (x, z) in Cells(8))
            {
                if (!RailNodes.TryGetStation(x, z, out var station, out var links)) continue;
                var spans = StationLayout.Spans(station, links).ToList();
                for (var dir = 0; dir < 2; dir++)
                    if ((links & (1 << dir)) != 0 && RailLinks.Of((x, z, dir)) is { } link)
                        spans.AddRange(link.Spans);
                foreach (var span in spans)
                {
                    var (px, py, pz) = ((int)MathF.Floor(span.Start.X), (int)MathF.Floor(span.Start.Y), (int)MathF.Floor(span.Start.Z));
                    points++;
                    foreach (var site in DungeonPlacement.SitesNear(px, pz, 0))
                    {
                        if (px < site.MinX || px > site.MaxX || pz < site.MinZ || pz > site.MaxZ) continue;
                        near++;
                        Assert.False(py + RailTunnelConfig.TunnelHeight >= site.BottomY && py - 1 <= site.TopY,
                            $"seed {seed}: the track at ({px}, {py}, {pz}) runs through {site.Spec.Name}, rows {site.BottomY}..{site.TopY}");
                    }
                }
            }
        }
        _output.WriteLine($"{points} span ends checked, {near} of them over or under a dungeon");
        Assert.True(points > 0);
    }

    private static (int, int, int) Key(System.Numerics.Vector3 p) =>
        ((int)MathF.Round(p.X * 10f), (int)MathF.Round(p.Y * 10f), (int)MathF.Round(p.Z * 10f));

    [Fact]
    public void HowFarTheLinesLieAndHowLongTheSystemsRun()
    {
        var seeds = new[] { WorldSeed.Default, 1, 2, 3, 4 };
        var anySystem = false;
        foreach (var seed in seeds)
        {
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            var nearest = double.MaxValue;
            var seen = new HashSet<(int, int)>();
            var lengths = new List<float>();
            var stations = new List<int>();
            const int rings = 6;
            foreach (var (x, z) in Cells(rings))
            {
                if (!RailNodes.TryGetStation(x, z, out var start, out _) || !seen.Add((x, z))) continue;
                nearest = Math.Min(nearest, Math.Sqrt((double)start.X * start.X + (double)start.Z * start.Z));
                // Walk the system the station belongs to
                var length = 0f;
                var count = 0;
                var queue = new Queue<(int, int)>([(x, z)]);
                while (queue.Count > 0)
                {
                    var (cx, cz) = queue.Dequeue();
                    count++;
                    RailNodes.TryGetStation(cx, cz, out _, out var links);
                    for (var k = 0; k < 4; k++)
                    {
                        if ((links & (1 << k)) == 0) continue;
                        var (nx, nz) = (cx + RailNodes.Neighbors[k].X, cz + RailNodes.Neighbors[k].Z);
                        if (k < 2 && RailLinks.Of(RailLinks.KeyOf(cx, cz, nx, nz)) is { } link) length += link.Length;
                        if (k >= 2 && RailLinks.Of(RailLinks.KeyOf(cx, cz, nx, nz)) is { } back) length += back.Length;
                        if (Math.Abs(nx) <= rings + 4 && Math.Abs(nz) <= rings + 4 && seen.Add((nx, nz))) queue.Enqueue((nx, nz));
                    }
                }
                lengths.Add(length / 2f);
                stations.Add(count);
            }
            if (lengths.Count == 0)
            {
                _output.WriteLine($"seed {seed}: no railway within {rings} cells");
                continue;
            }
            anySystem = true;
            lengths.Sort();
            _output.WriteLine($"seed {seed}: nearest station {nearest:0} blocks from spawn; {lengths.Count} systems, "
                              + $"median {lengths[lengths.Count / 2]:0} blocks of line (max {lengths[^1]:0}), "
                              + $"stations per system median {stations.Order().ElementAt(stations.Count / 2)} (max {stations.Max()})");
        }
        Assert.True(anySystem);
    }
}
