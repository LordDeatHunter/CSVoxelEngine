using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Railway;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.RailTunnels;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.RailTunnels;

/// <summary>
/// What the old railways stamp into generated chunks (Dynamic): every span worldgen lays has room for a cart and its rider
/// and ground under it all along (so the track watch never breaks it), across every chunk seam; every timber post stands
/// on something and every lantern hangs from or stands on something; an outpost's station opens off the end of its
/// gallery onto its platform, and an outpost that leads to a waystone holds one; a Legacy world builds none. Prints what
/// the stage costs on the chunks a line crosses.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RailTunnelStampTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public RailTunnelStampTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    // The lines and stations nearest the origin
    private static List<RailLink> LinksNearOrigin(int count)
    {
        var found = new List<(double, RailLink)>();
        for (var x = -5; x <= 5; x++)
        for (var z = -5; z <= 5; z++)
        for (var dir = 0; dir < 2; dir++)
        {
            if (!RailNodes.TryGetStation(x, z, out _, out var links) || (links & (1 << dir)) == 0) continue;
            if (RailLinks.Of((x, z, dir)) is not { } link) continue;
            var middle = link.Path.PointAt(link.Path.Length * 0.5f);
            found.Add((Math.Sqrt(middle.X * middle.X + middle.Z * middle.Z), link));
        }
        return found.OrderBy(f => f.Item1).Take(count).Select(f => f.Item2).ToList();
    }

    [Fact]
    public void EveryLaidSpanHasRoomForACartAndGroundUnderItAndItsTimberHolds()
    {
        var links = LinksNearOrigin(2);
        Assert.NotEmpty(links);
        var region = new Region();
        var terrain = new TrackTerrain((x, y, z) =>
        {
            var (id, state) = region.Cell(x, y, z);
            return BlockType.IsSolidCell(id, state);
        });
        var limits = TrackLimits.Current;
        var spans = new List<GeneratedSpan>();
        foreach (var link in links)
        {
            spans.AddRange(link.Spans.Where((_, k) => !link.Missing[k]));
            foreach (var station in new[] { link.A, link.B })
            {
                RailNodes.TryGetStation(station.CellX, station.CellZ, out _, out var mask);
                spans.AddRange(StationLayout.Spans(station, mask));
            }
        }

        var checkedSpans = 0;
        foreach (var span in spans.Distinct())
        {
            var curve = new TrackCurve(span.Start, Heading(span.StartYaw, span.StartGrade), span.End, -Heading(span.EndYaw, span.EndGrade));
            for (var i = 0; i <= curve.Segments; i++)
            {
                var (x, y, z) = (curve.Sample(i) + new Vector3(0f, TrackRules.ClearanceLift, 0f)).BlockCell();
                Assert.False(terrain.Solid(x, y, z) == true || terrain.Solid(x, y + 1, z) == true,
                    $"the track from {span.Start} to {span.End} is blocked at ({x}, {y}, {z}) by {region.Cell(x, y, z).Id}"
                    + $" / {region.Cell(x, y + 1, z).Id}");
            }
            Assert.True(TrackRules.Supported(curve, terrain, limits, out _) == true, $"the track from {span.Start} to {span.End} lacks ground");
            checkedSpans++;
        }
        _output.WriteLine($"{checkedSpans} spans of {links.Count} lines and their stations hold");

        ushort beam = ContentRegistry.RequireBlock("oak_support_beam").Id, lantern = ContentRegistry.RequireBlock("lantern").Id;
        int posts = 0, lanterns = 0;
        foreach (var (x, y, z, id, state) in region.Generated())
        {
            if (id == beam && (state & Placement.UprightHollow) != 0)
            {
                posts++;
                Assert.True(BlockType.IsSolid(region.Cell(x, y - 1, z).Id), $"the post at ({x}, {y}, {z}) stands on nothing");
            }
            else if (id == lantern)
            {
                lanterns++;
                var held = (state & 1) != 0 ? region.Cell(x, y - 1, z).Id : region.Cell(x, y + 1, z).Id;
                Assert.True(BlockType.IsSolid(held), $"the lantern at ({x}, {y}, {z}) is held by nothing");
            }
        }
        Assert.True(posts > 0 && lanterns > 0);
    }

    [Fact]
    public void AnOutpostsStationOpensOffItsGalleryAndAWaystoneOutpostHoldsItsWaystone()
    {
        OutpostSite? station = null, waystone = null;
        for (var ring = 0; ring <= 6 && (station == null || waystone == null); ring++)
        for (var x = -ring; x <= ring; x++)
        for (var z = -ring; z <= ring; z++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(z)) != ring || !OutpostSites.TryGetSite(x, z, out var site)) continue;
            var lead = RailNodes.LeadOf(site);
            if (lead == OutpostLead.Station) station ??= site;
            if (lead == OutpostLead.Waystone) waystone ??= site;
        }
        Assert.NotNull(station);
        Assert.NotNull(waystone);

        var region = new Region();
        RailNodes.TryGetStation(station.CellX, station.CellZ, out var node, out _);
        var gallery = station.Galleries[node.Gallery];
        // Walk from the hall's center out along the gallery onto the platform: floor under, two cells of headroom
        for (var t = gallery.Start; t <= gallery.End + 3; t++)
        {
            var (x, z) = gallery.Column(station.CenterX, station.CenterZ, t, 0);
            Assert.True(BlockType.IsSolid(region.Cell(x, station.FloorY - 1, z).Id), $"no floor at gallery step {t}");
            for (var h = 0; h < 2; h++)
                Assert.False(BlockType.IsSolid(region.Cell(x, station.FloorY + h, z).Id),
                    $"the way from the hall to the station is shut at step {t} ({region.Cell(x, station.FloorY + h, z).Id})");
        }

        var shrine = OutpostStamp.ShrineOf(waystone)!.Value;
        var stone = ContentRegistry.RequireBlock("waystone_underground").Id;
        var found = false;
        for (var x = shrine.OriginX; x < shrine.OriginX + shrine.Template.Size; x++)
        for (var z = shrine.OriginZ; z < shrine.OriginZ + shrine.Template.Size; z++)
        for (var y = shrine.OriginY; y < shrine.OriginY + shrine.Template.Height; y++)
            found |= region.Cell(x, y, z).Id == stone;
        Assert.True(found, "the outpost that leads to a waystone holds none");
    }

    [Fact]
    public void ALegacyWorldBuildsNoRailway()
    {
        WorldSeed.Apply(WorldSeed.Default);
        Assert.False(RailNodes.Active);
        for (var x = -3; x <= 3; x++)
        for (var z = -3; z <= 3; z++)
            Assert.False(RailNodes.TryGetStation(x, z, out _, out _));
        Assert.Empty(RailTrackLayout.SpansAt(0, 0));
    }

    [Fact]
    public void WhatTheStageCostsOnTheChunksALineCrosses()
    {
        var link = LinksNearOrigin(1).Single();
        var timer = new WorldgenStageTimer();
        var clock = Stopwatch.StartNew();
        RailPlans.Of(link);
        var plan = clock.Elapsed.TotalMilliseconds;
        var chunks = new HashSet<(int, int, int)>();
        foreach (var sample in link.Samples)
        for (var dy = -1; dy <= 1; dy++)
            chunks.Add(((int)MathF.Floor(sample.Point.X) >> 4, ((int)MathF.Floor(sample.Point.Y) >> 4) + dy, (int)MathF.Floor(sample.Point.Z) >> 4));
        foreach (var (cx, cy, cz) in chunks)
            ChunkTerrainFill.GenerateBlockData(new VoxelEngine.Chunks.Chunk(null!, new Vector3(cx, cy, cz), false), timer);
        var stage = timer.TicksOf(WorldgenStageTimer.Stage.RailTunnels) * 1000.0 / Stopwatch.Frequency;
        _output.WriteLine($"a line of {link.Length:0} blocks: plan {plan:0} ms; the stage {stage / chunks.Count:0.00} ms a chunk "
                          + $"over the {chunks.Count} chunks it crosses");
        Assert.True(chunks.Count > 0);
    }

    private static Vector3 Heading(float yaw, float grade) =>
        Vector3.Normalize(TrackHeading.Horizontal(yaw) + new Vector3(0f, grade, 0f));

    // Generated chunks, made as they are asked for
    private sealed class Region
    {
        private readonly Dictionary<(int, int, int), (ushort[] Blocks, byte[]? State)> _chunks = new();

        private (ushort[] Blocks, byte[]? State) Chunk(int cx, int cy, int cz)
        {
            if (_chunks.TryGetValue((cx, cy, cz), out var data)) return data;
            var chunk = new VoxelEngine.Chunks.Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            data = (chunk.Storage.ToDense(), chunk.StateArray);
            _chunks[(cx, cy, cz)] = data;
            return data;
        }

        public (ushort Id, byte State) Cell(int x, int y, int z)
        {
            const int shift = VoxelEngine.Chunks.Chunk.SizeShift, mask = VoxelEngine.Chunks.Chunk.SizeMask;
            var (blocks, state) = Chunk(x >> shift, y >> shift, z >> shift);
            var index = VoxelEngine.Chunks.Chunk.Idx(x & mask, y & mask, z & mask);
            return (blocks[index], state?[index] ?? 0);
        }

        /// <summary>Every non-air cell of the chunks generated so far.</summary>
        public IEnumerable<(int X, int Y, int Z, ushort Id, byte State)> Generated()
        {
            const int shift = VoxelEngine.Chunks.Chunk.SizeShift, size = VoxelEngine.Chunks.Chunk.Size;
            foreach (var ((cx, cy, cz), (blocks, state)) in _chunks.ToList())
            for (var x = 0; x < size; x++)
            for (var y = 0; y < size; y++)
            for (var z = 0; z < size; z++)
            {
                var index = VoxelEngine.Chunks.Chunk.Idx(x, y, z);
                if (blocks[index] == BlockType.Air) continue;
                yield return ((cx << shift) + x, (cy << shift) + y, (cz << shift) + z, blocks[index], state?[index] ?? 0);
            }
        }
    }
}
