using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>
/// Taking a section out of a span (<see cref="TrackSection"/>, <see cref="TrackCut"/>): what is left lies where it lay,
/// joins the track it joined, costs what the section did not give back and carries the carts that stood on it; and the
/// ground lost under a span takes only the stretch it held (<see cref="TrackWatch"/>).
/// </summary>
public sealed class TrackCutTests
{
    private static TrackSpan Curve(TrackGraph graph, int rails = 13) =>
        graph.AddSpan(graph.AddNode(new Vector3(0.5f, 64f, 0.5f), 0f, 0f), 1,
            graph.AddNode(new Vector3(16.5f, 66f, 10.5f), TrackHeading.YawOf(3), 0.1f), -1, TrackLook.Old, rails);

    private static float DistanceTo(TrackCurve curve, Vector3 point) =>
        Enumerable.Range(0, 401).Min(i => Vector3.Distance(curve.PointAt(curve.Length * i / 400f), point));

    [Fact]
    public void ACutLeavesTheRestOfTheTrackWhereItLay()
    {
        var graph = new TrackGraph();
        var span = Curve(graph);
        var section = TrackSection.At(span.Length, span.Length / 2f);

        var cut = TrackCut.Cut(graph, span, section);

        Assert.Null(graph.Span(span.Id));
        Assert.Equal(2, graph.Spans.Count);
        foreach (var stub in new[] { cut.Before!, cut.After! })
        {
            Assert.Equal(span.Look, stub.Look);
            for (var i = 0; i <= 10; i++)
                Assert.True(DistanceTo(span.Curve, stub.Curve.PointAt(stub.Length * i / 10f)) < 0.15f,
                    "a stub strayed from the track it was cut from");
        }
        Assert.True(DistanceTo(cut.Before!.Curve, span.Curve.PointAt(section.Middle)) > 1f);
        Assert.True(DistanceTo(cut.After!.Curve, span.Curve.PointAt(section.Middle)) > 1f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.3f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void NoRailIsMadeOrLostWhereverTheCutFalls(float share)
    {
        var graph = new TrackGraph();
        var span = Curve(graph);

        var cut = TrackCut.Cut(graph, span, TrackSection.At(span.Length, span.Length * share));

        Assert.Equal(span.Rails, cut.Rails + graph.Spans.Values.Sum(s => s.Rails));
        Assert.All(graph.Spans.Values, s => Assert.True(s.Length >= TrackSection.MinStubBlocks - 0.1f));
        // Every node left holds track
        Assert.All(graph.Nodes.Values, n => Assert.False(n.IsBare));
    }

    [Fact]
    public void AShortSpanGoesWhole()
    {
        var graph = new TrackGraph();
        var span = graph.AddSpan(graph.AddNode(new Vector3(0f, 64f, 0f), 0f, 0f), 1,
            graph.AddNode(new Vector3(3f, 64f, 0f), 0f, 0f), -1, TrackLook.New, 2);

        var cut = TrackCut.Cut(graph, span, TrackSection.At(span.Length, 1.5f));

        Assert.Equal(2, cut.Rails);
        Assert.Empty(graph.Spans);
        Assert.Empty(graph.Nodes);
    }

    [Fact]
    public void ASwitchStaysSetToWhatIsLeftOfItsWay()
    {
        var graph = new TrackGraph();
        var span = Curve(graph);
        var fork = graph.Node(span.NodeA)!;
        graph.AddSpan(fork, 1, graph.AddNode(new Vector3(14.5f, 64f, 0.5f), 0f, 0f), -1, TrackLook.New, 7);
        graph.SetSwitch(fork.Id, 1, span.Id);

        var cut = TrackCut.Cut(graph, span, TrackSection.At(span.Length, span.Length / 2f));

        Assert.Equal(cut.Before!.Id, fork.Selected(1));
    }

    [Fact]
    public void ACartOnWhatIsLeftStaysWhereItStands()
    {
        var graph = new TrackGraph();
        var span = Curve(graph);
        var carts = new CartManager(mirror: false);
        var near = carts.Add(CartKind.Plain, graph, span, 3f)!;
        var far = carts.Add(CartKind.Plain, graph, span, span.Length - 3f)!;
        var (nearAt, farAt) = (near.Position, far.Position);
        var section = TrackSection.At(span.Length, span.Length / 2f);

        var cut = TrackCut.Cut(graph, span, section);
        carts.Rehome(span, section, cut, graph);

        Assert.Equal(cut.Before!.Id, near.SpanId);
        Assert.Equal(cut.After!.Id, far.SpanId);
        Assert.True(Vector3.Distance(nearAt, near.Position) < 0.2f);
        Assert.True(Vector3.Distance(farAt, far.Position) < 0.2f);
    }

    [Fact]
    public void LostGroundNamesTheStretchThatHangs()
    {
        var graph = new TrackGraph();
        var span = graph.AddSpan(graph.AddNode(new Vector3(0.5f, 64f, 0.5f), 0f, 0f), 1,
            graph.AddNode(new Vector3(24.5f, 64f, 0.5f), 0f, 0f), -1, TrackLook.New, 12);
        var hole = (int)MathF.Ceiling(TrackLimits.Default.MaxBridgeBlocks) + 2;
        var terrain = new TrackTerrain((x, y, _) => y < 64 && !(x >= 8 && x < 8 + hole));

        Assert.False(TrackRules.Supported(span.Curve, terrain, TrackLimits.Default, out var gap));

        Assert.InRange(gap.From, 6f, 8f);
        Assert.InRange(gap.To, 8f + hole - 1.5f, 8f + hole + 0.5f);
        // With that stretch out, both ends hold on their own
        var cut = TrackCut.Cut(graph, span, TrackSection.Fit(span.Length, gap.From, gap.To));
        foreach (var stub in new[] { cut.Before!, cut.After! })
            Assert.True(TrackRules.Supported(stub.Curve, terrain, TrackLimits.Default, out _));
    }
}
