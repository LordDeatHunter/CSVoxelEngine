using System.Linq;
using System.Numerics;
using VoxelEngine.Railway;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>Taking a section out of a span (<see cref="TrackSection"/>, <see cref="TrackCut"/>).</summary>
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
}
