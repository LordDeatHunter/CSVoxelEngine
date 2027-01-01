using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Railway;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>The rules of laying track (<see cref="TrackPlanner"/>, <see cref="TrackRules"/>, <see
/// cref="TrackCurve"/>).</summary>
public sealed class TrackPlannerTests
{
    private const int GroundTop = 63;
    private static readonly TrackLimits Limits = TrackLimits.Default;

    // Flat ground whose top cell is GroundTop, with extra solid cells and holes
    private static TrackTerrain Flat(ISet<(int, int, int)>? solid = null, ISet<(int, int)>? holes = null) =>
        new((x, y, z) =>
        {
            if (solid != null && solid.Contains((x, y, z))) return true;
            if (holes != null && holes.Contains((x, z))) return false;
            return y <= GroundTop;
        });

    private static Vector3 OnGround(int x, int z) => new(x + 0.5f, GroundTop + 1, z + 0.5f);

    private static TrackPlan PlanFrom(TrackGraph graph, Vector3 start, float lookYaw, Vector3 end, TrackTerrain terrain) =>
        TrackPlanner.Plan(graph, TrackPlanner.StartAt(graph, start, lookYaw), end, terrain, Limits);

    [Fact]
    public void EveryLimitRefusesTheSpanThatBreaksIt()
    {
        var graph = new TrackGraph();
        Assert.Equal(TrackVerdict.TooShort, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(1, 0), Flat()).Verdict);
        var far = (int)Limits.MaxSpanBlocks + 4;
        Assert.Equal(TrackVerdict.TooLong, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(far, 0), Flat()).Verdict);
        // Almost straight to the side of the heading: far tighter than any allowed curve
        Assert.Equal(TrackVerdict.TooSharp, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(1, 8), Flat()).Verdict);
        // Behind the layer
        Assert.Equal(TrackVerdict.TooSharp, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(-8, 0), Flat()).Verdict);
        // A wall across the way, and a hill climbed far steeper than the grade allows
        var wall = new HashSet<(int, int, int)> { (5, GroundTop + 1, 0) };
        Assert.Equal(TrackVerdict.Blocked, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(10, 0), Flat(wall)).Verdict);
        var steep = PlanFrom(graph, OnGround(0, 0), 0f, OnGround(4, 0) + new Vector3(0f, 4f, 0f), Flat());
        Assert.Equal(TrackVerdict.TooSteep, steep.Verdict);
    }

    [Fact]
    public void ASpanLaidOnFromAnEndJoinsItWithoutAGapOrAKink()
    {
        var graph = new TrackGraph();
        var first = TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(8, 3), Flat()))!;
        Assert.NotNull(first);

        // A click on the first span's end, looking on along it, continues from that node
        var end = first.Curve.End;
        var second = TrackPlanner.Lay(graph, PlanFrom(graph, end, TrackHeading.YawOf(first.Curve.DirectionAt(first.Length)),
            OnGround(18, 12), Flat()))!;
        Assert.NotNull(second);

        Assert.Equal(first.NodeB, second.NodeA);
        Assert.Equal(first.Curve.End, second.Curve.Start);
        var arriving = first.Curve.DirectionAt(first.Length);
        var leaving = second.Curve.DirectionAt(0f);
        Assert.True(Vector3.Dot(arriving, leaving) > 0.995f, $"kink: {arriving} then {leaving}");
        // The joint node has one span on each side, so it is no switch
        Assert.False(graph.Node(second.NodeA)!.IsSwitch);
    }

    [Fact]
    public void TakingASpanOutFreesItsCellsAndItsBareNodes()
    {
        var graph = new TrackGraph();
        var span = TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(10, 0), Flat()))!;
        var cell = OnGround(5, 0).BlockCell();
        Assert.Contains(span.Id, graph.SpansIn(cell.X, cell.Y, cell.Z));

        Assert.True(graph.RemoveSpan(span.Id));

        Assert.Empty(graph.SpansIn(cell.X, cell.Y, cell.Z));
        Assert.Empty(graph.Nodes);
    }
}
