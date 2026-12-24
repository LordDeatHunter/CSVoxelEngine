using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Railway;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>
/// The rules of laying track (<see cref="TrackPlanner"/>, <see cref="TrackRules"/>, <see cref="TrackCurve"/>): a click
/// straight ahead lays a straight line and one to the side a smooth arc, every limit (length, turn, grade, headroom,
/// ground) refuses a span that breaks it, the cost grows with length, and spans laid on from an end join it without a
/// gap or a kink, while a second span off the same side of a node makes a switch.
/// </summary>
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
    public void AClickStraightAheadLaysAStraightLineOfItsChordsLength()
    {
        var plan = PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(12, 0), Flat());

        Assert.True(plan.Ok, plan.Reason);
        Assert.True(float.IsPositiveInfinity(plan.Curve.MinRadius()));
        Assert.Equal(12f, plan.Curve.Length, 2);
    }

    [Fact]
    public void AClickOffToTheSideLaysAnArcOfEvenRadius()
    {
        // A quarter turn: start heading +X, end 10 ahead and 10 to the side
        var plan = PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(10, 10), Flat());

        Assert.True(plan.Ok, plan.Reason);
        var curve = plan.Curve;
        var center = OnGround(0, 10);
        var radii = new List<float>();
        for (var i = 0; i <= curve.Segments; i++) radii.Add(Vector3.Distance(curve.Sample(i), center));
        // Within a few percent of a true circle all the way round
        Assert.True(radii.Max() - radii.Min() < 0.04f * 10f, $"radius spread {radii.Min()}..{radii.Max()}");
        // It ends heading along +Z: a quarter of the way round
        Assert.True(Vector3.Dot(curve.DirectionAt(curve.Length), Vector3.UnitZ) > 0.99f);
    }

    [Fact]
    public void DistanceAlongACurveIsArcLength()
    {
        var curve = PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(10, 10), Flat()).Curve;

        for (var s = 0f; s + 0.5f < curve.Length; s += 0.5f)
            Assert.InRange(Vector3.Distance(curve.PointAt(s), curve.PointAt(s + 0.5f)), 0.49f, 0.501f);
    }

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
    public void TheWheelTurnsAFreeStartByWholeHeadingsAndAJointOntoItsOtherSide()
    {
        var graph = new TrackGraph();
        var free = TrackPlanner.StartAt(graph, OnGround(0, 0), 0.1f);
        Assert.Equal(TrackHeading.YawOf(TrackHeading.Nearest(free.Yaw) + 3),
            TrackPlanner.StartAt(graph, OnGround(0, 0), 0.1f, turn: 3).Yaw, 4);

        // A joint keeps the track's own line, or the two would meet in a kink: a notch leaves it the other way
        TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(12, 0), Flat()), TrackLook.New);
        var onward = TrackPlanner.StartAt(graph, OnGround(12, 0), 0f);
        var turned = TrackPlanner.StartAt(graph, OnGround(12, 0), 0f, turn: 1);
        Assert.Equal(onward.NodeId, turned.NodeId);
        Assert.Equal(onward.Yaw, turned.Yaw);
        Assert.Equal(-onward.Sign, turned.Sign);
    }

    [Theory]
    [InlineData(80f)]
    [InlineData(100f)]
    [InlineData(-80f)]
    [InlineData(-100f)]
    public void AnEndLookedAtFromTheSideGoesOnPastItself(float yawDegrees)
    {
        var graph = new TrackGraph();
        TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(12, 0), Flat()), TrackLook.New);

        var far = TrackPlanner.StartAt(graph, OnGround(12, 0), MathUtils.ToRadians(yawDegrees));
        var near = TrackPlanner.StartAt(graph, OnGround(0, 0), MathUtils.ToRadians(yawDegrees));

        Assert.True(far.Outward.X > 0.9f);
        Assert.True(near.Outward.X < -0.9f);
    }

    [Fact]
    public void TheAimTakesTheSpanAtThePointItCrosses()
    {
        var graph = new TrackGraph();
        TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(12, 0), Flat()), TrackLook.New);
        var over = OnGround(6, 0);
        var eye = over + new Vector3(0f, 1.7f, 3f);

        Assert.True(graph.Pick(eye, Vector3.Normalize(over - eye), 10f, 0.55f, out _, out _, out var along));

        Assert.Equal(6f, along, 0.26f);
    }

    [Fact]
    public void TheWheelTurnsAFreeEndButNotOneThatJoinsTrack()
    {
        var graph = new TrackGraph();
        var start = TrackPlanner.StartAt(graph, OnGround(0, 0), 0f);
        var turned = TrackPlanner.Plan(graph, start, OnGround(20, 0), Flat(), Limits, turn: 2);
        Assert.True(turned.Ok, turned.Reason);
        Assert.Equal(2, TrackHeading.Nearest(TrackHeading.YawOf(turned.Curve.DirectionAt(turned.Curve.Length))));

        TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(14, 0), 0f, OnGround(24, 0), Flat()), TrackLook.New);
        var plain = TrackPlanner.Plan(graph, start, OnGround(14, 0), Flat(), Limits);
        var joined = TrackPlanner.Plan(graph, start, OnGround(14, 0), Flat(), Limits, turn: 2);
        Assert.Equal(plain.Curve.DirectionAt(plain.Curve.Length), joined.Curve.DirectionAt(joined.Curve.Length));
    }

    [Fact]
    public void AShortGapIsBridgedAndAWideOneIsNot()
    {
        var bridge = (int)MathF.Floor(Limits.MaxBridgeBlocks) - 1;
        var narrow = new HashSet<(int, int)>();
        for (var x = 5; x < 5 + bridge; x++) narrow.Add((x, 0));
        var wide = new HashSet<(int, int)>();
        for (var x = 3; x < 3 + bridge + 4; x++) wide.Add((x, 0));

        Assert.True(PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(14, 0), Flat(holes: narrow)).Ok);
        Assert.Equal(TrackVerdict.NoGround,
            PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(14, 0), Flat(holes: wide)).Verdict);
    }

    [Fact]
    public void AnUnloadedCellRefusesTheSpanAsNotLoaded()
    {
        var unloaded = new TrackTerrain((x, y, _) => x >= 6 ? null : y <= GroundTop);

        var plan = PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(10, 0), unloaded);

        Assert.Equal(TrackVerdict.NotLoaded, plan.Verdict);
    }

    [Fact]
    public void ALongerSpanNeverCostsFewerRails()
    {
        var last = 0;
        for (var length = 2; length <= (int)Limits.MaxSpanBlocks; length++)
        {
            var plan = PlanFrom(new TrackGraph(), OnGround(0, 0), 0f, OnGround(length, 0), Flat());
            Assert.True(plan.Rails >= last, $"{length} blocks cost {plan.Rails} after {last}");
            Assert.True(plan.Rails >= 1);
            last = plan.Rails;
        }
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
    public void ASecondSpanOffTheSameSideOfANodeMakesASwitch()
    {
        var graph = new TrackGraph();
        var trunk = TrackPlanner.Lay(graph, PlanFrom(graph, OnGround(0, 0), 0f, OnGround(8, 0), Flat()))!;
        var fork = trunk.Curve.End;
        var straight = TrackPlanner.Lay(graph, PlanFrom(graph, fork, 0f, OnGround(18, 0), Flat()));
        var branch = TrackPlanner.Lay(graph, PlanFrom(graph, fork, 0f, OnGround(18, 7), Flat()));

        Assert.NotNull(straight);
        Assert.NotNull(branch);
        var node = graph.Node(trunk.NodeB)!;
        Assert.True(node.IsSwitch);
        Assert.True(graph.SetSwitch(node.Id, straight!.SignA, branch!.Id));
        Assert.Equal(branch.Id, node.Selected(straight.SignA));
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
