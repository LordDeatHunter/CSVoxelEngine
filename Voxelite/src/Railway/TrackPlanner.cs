using System;
using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// How a player lays track, Create-style: a first click sets the start (a free point on the ground with the look's
/// direction among the sixteen, or the end of track already there, which the new span continues in its own direction),
/// a second click the end. The end's direction makes the span a circular arc (the start's turned by twice the turn to
/// the chord, snapped to the sixteen), so a click straight ahead lays a straight line and one off to the side a smooth
/// curve; a click on an existing node joins it, against the side that faces the start. The layer turns either end on by
/// steps of the sixteen (the wheel, <see cref="RailClicks.Turn"/>). The grade follows the chord, so
/// a span up a hill is an even slope and two in a row climb on without a bump. <see cref="Plan"/> builds and judges a
/// span, which the ghost shows; <see cref="Lay"/> puts a judged plan into the graph. GL-free.
/// </summary>
public static class TrackPlanner
{
    /// <summary>How near to a node a click joins it, in blocks.</summary>
    public const float NodeSnapBlocks = 0.9f;

    /// <summary>The largest turn one span makes from its start's direction, in radians (a quarter turn).</summary>
    public const float MaxTurn = MathF.PI / 2f;

    // How little of the look may lie along a track end for it to count as seen from the side (the cosine)
    private const float SidewaysLook = 0.4f;

    /// <summary>
    /// The start a first click at <paramref name="point"/> (the top of the clicked block) sets, looking along
    /// <paramref name="lookYaw"/>: the node there, on the side that best faces the look, or a new point with the look's
    /// direction snapped to the sixteen; a look from the side of an end of track goes on past the end.
    /// <paramref name="turn"/> steps turn a new point's direction on; a node keeps its
    /// own, so there each step only swaps the side the span leaves on.
    /// </summary>
    public static TrackEnd StartAt(TrackGraph graph, Vector3 point, float lookYaw, int turn = 0)
    {
        var look = TrackHeading.Horizontal(lookYaw);
        if (graph.NodeNear(point, NodeSnapBlocks) is { } node)
        {
            var onward = Vector3.Dot(node.Outward(1).FlattenY(), look);
            var sign = onward >= 0f ? 1 : -1;
            // Looked at from the side, an end of track goes on past its end, not back over itself
            if (MathF.Abs(onward) < SidewaysLook && node.Side(sign).Count > 0 && node.Side(-sign).Count == 0) sign = -sign;
            return new TrackEnd(node.Id, node.Position, node.Yaw, node.Grade, turn % 2 == 0 ? sign : -sign);
        }
        return new TrackEnd(0, point, TrackHeading.Turned(lookYaw, turn), 0f, 1);
    }

    /// <summary>
    /// The span from <paramref name="start"/> to a second click at <paramref name="endPoint"/>, judged against the rules
    /// and the blocks (never the rails: the caller knows the layer's pack). Its rails are what it costs.
    /// <paramref name="turn"/> steps turn the end's direction on from the arc's own (an S-curve, a lane beside the
    /// first); an end that joins a node keeps the node's.
    /// </summary>
    public static TrackPlan Plan(TrackGraph graph, TrackEnd start, Vector3 endPoint, TrackTerrain terrain, TrackLimits limits,
        int turn = 0)
    {
        var startOut = start.Outward.FlattenY().NormalizeSafeOr(Vector3.UnitX);
        var startYaw = TrackHeading.YawOf(startOut);
        var endNode = graph.NodeNear(endPoint, NodeSnapBlocks);
        if (endNode != null && endNode.Id == start.NodeId) endNode = null;
        var endPosition = endNode?.Position ?? endPoint;
        var chord = endPosition - start.Position;
        var run = chord.FlattenY().Length();
        var grade = run > 1e-3f ? chord.Y / run : 0f;
        var chordYaw = run > 1e-3f ? TrackHeading.YawOf(chord) : startYaw;
        var turnToChord = TrackHeading.Turn(startYaw, chordYaw);
        // A turned end is no arc of its chord: how tight its curve gets is the radius rule's to judge
        var sharp = (turn == 0 || endNode != null) && MathF.Abs(turnToChord) > MaxTurn / 2f + 1e-3f;

        // A new start takes the chord's grade, so a span up a hill is one even slope
        if (start.NodeId == 0) start = start with { Grade = grade };

        TrackEnd end;
        if (endNode != null)
        {
            var back = (start.Position - endNode.Position).FlattenY();
            var sign = Vector3.Dot(endNode.Outward(1).FlattenY(), back) >= 0f ? 1 : -1;
            end = new TrackEnd(endNode.Id, endNode.Position, endNode.Yaw, endNode.Grade, sign);
        }
        else
        {
            var clamped = Math.Clamp(turnToChord, -MaxTurn / 2f, MaxTurn / 2f);
            var endYaw = TrackHeading.Turned(startYaw + 2f * clamped, turn);
            end = new TrackEnd(0, endPoint, endYaw, grade, -1);
        }

        var curve = new TrackCurve(start.Position, start.Outward, end.Position, end.Outward);
        var rails = limits.RailsFor(curve.Length);
        var verdict = run < limits.MinSpanBlocks ? TrackVerdict.TooShort
            : sharp || Vector3.Dot(chord.FlattenY(), startOut) <= 0f ? TrackVerdict.TooSharp
            : TrackRules.Judge(curve, terrain, limits);
        return new TrackPlan(start, end, curve, rails, verdict);
    }

    /// <summary>
    /// Puts a plan the rules allow into the graph: its new nodes, then the span. Its ends must still be what the plan
    /// saw (a node it joins still there); null when one is gone.
    /// </summary>
    public static TrackSpan? Lay(TrackGraph graph, TrackPlan plan, TrackLook look = TrackLook.New)
    {
        if (!plan.Ok || Gone(graph, plan.Start) || Gone(graph, plan.End)) return null;
        var a = NodeOf(graph, plan.Start);
        var b = NodeOf(graph, plan.End);
        if (a == null || b == null || a == b) return null;
        return graph.AddSpan(a, plan.Start.Sign, b, plan.End.Sign, look, plan.Rails);
    }

    private static bool Gone(TrackGraph graph, TrackEnd end) => end.NodeId != 0 && graph.Node(end.NodeId) == null;

    private static TrackNode? NodeOf(TrackGraph graph, TrackEnd end) =>
        end.NodeId != 0 ? graph.Node(end.NodeId) : graph.AddNode(end.Position, end.Yaw, end.Grade);
}
