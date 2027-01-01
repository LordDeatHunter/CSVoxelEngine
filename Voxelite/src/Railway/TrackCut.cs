using System;
using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// What is left of a span after a section was cut out of it (<see cref="Cut"/>): the stub on its node A's side, the one
/// on node B's (null where the section reached that end), and the rails the section gives back. GL-free.
/// </summary>
public readonly record struct TrackCut(TrackSpan? Before, TrackSpan? After, int Rails)
{
    /// <summary>
    /// Takes <paramref name="section"/> out of a span: the span goes, and each end of it that stays becomes a span of its
    /// own from its old node to a new one at the cut, heading as the track did there, so new track goes on from it. A
    /// switch set to the span is set to the stub at that node. The rails are shared out by length, none made or lost.
    /// </summary>
    public static TrackCut Cut(TrackGraph graph, TrackSpan span, TrackSection section)
    {
        var length = span.Length;
        var keepA = section.From > 0f ? (int)MathF.Floor(span.Rails * section.From / length) : 0;
        var keepB = section.To < length ? (int)MathF.Floor(span.Rails * (length - section.To) / length) : 0;
        var a = graph.Node(span.NodeA)!;
        var b = graph.Node(span.NodeB)!;
        var setAtA = IsSetTo(a, span.SignA, span.Id);
        var setAtB = IsSetTo(b, span.SignB, span.Id);

        // The stubs go in before the span goes out, so its nodes are never bare in between
        var before = section.From > 0f
            ? graph.AddSpan(a, span.SignA, NodeAt(graph, span.Curve, section.From), -1, span.Look, keepA)
            : null;
        var after = section.To < length
            ? graph.AddSpan(NodeAt(graph, span.Curve, section.To), 1, b, span.SignB, span.Look, keepB)
            : null;
        graph.RemoveSpan(span.Id);
        if (before != null && setAtA) graph.SetSwitch(a.Id, span.SignA, before.Id);
        if (after != null && setAtB) graph.SetSwitch(b.Id, span.SignB, after.Id);
        return new TrackCut(before, after, span.Rails - keepA - keepB);
    }

    private static bool IsSetTo(TrackNode node, int sign, int spanId) =>
        node.Side(sign).Count > 1 && node.Selected(sign) == spanId;

    // A new node on the curve, its direction the curve's toward the span's node B
    private static TrackNode NodeAt(TrackGraph graph, TrackCurve curve, float distance)
    {
        var tangent = curve.TangentAt(distance);
        var run = MathF.Max(1e-4f, tangent.FlattenY().Length());
        return graph.AddNode(curve.PointAt(distance), TrackHeading.YawOf(tangent), tangent.Y / run);
    }
}
