using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway;

/// <summary>
/// Puts worldgen's track (<see cref="TrackGenerator.Layout"/>) into one world's graph, on the authoritative side: every
/// <see cref="SweepSeconds"/> each loaded chunk column not yet asked gets its generated spans, joined at shared ends to the
/// nodes already there, and is remembered (<see cref="Columns"/>, saved with the track); a span that asks for a cart gets
/// one set down halfway along it. Does nothing while no layout is set. Main thread only.
/// </summary>
public sealed class TrackGeneration(TrackGraph graph, CartManager carts)
{
    private const float SweepSeconds = 0.5f;
    private const float JoinBlocks = 0.01f;

    private readonly HashSet<(int X, int Z)> _columns = [];
    private float _clock;

    /// <summary>The chunk columns whose generated track has been laid.</summary>
    public IReadOnlyCollection<(int X, int Z)> Columns => _columns;

    /// <summary>Marks a column as laid (a save restoring it).</summary>
    public void MarkLaid(int cx, int cz) => _columns.Add((cx, cz));

    /// <summary>Lays the generated track of the loaded columns not asked yet.</summary>
    public void Update(ChunkManager chunks, float deltaTime)
    {
        if (TrackGenerator.Layout is not { } layout) return;
        _clock -= deltaTime;
        if (_clock > 0f) return;
        _clock = SweepSeconds;
        foreach (var chunk in chunks.Chunks.Values)
        {
            var column = ((int)chunk.Position.X, (int)chunk.Position.Z);
            if (_columns.Contains(column)) continue;
            _columns.Add(column);
            LayColumn(layout(column.Item1, column.Item2));
        }
    }

    /// <summary>Lays one column's generated spans into the graph.</summary>
    public void LayColumn(IReadOnlyList<GeneratedSpan> spans)
    {
        foreach (var span in spans)
        {
            var outStart = Direction(span.StartYaw, span.StartGrade);
            var outEnd = -Direction(span.EndYaw, span.EndGrade);
            var (a, signA) = NodeFor(span.Start, span.StartYaw, span.StartGrade, outStart);
            var (b, signB) = NodeFor(span.End, span.EndYaw, span.EndGrade, outEnd);
            if (a == b) continue;
            var curve = new TrackCurve(a.Position, a.Outward(signA), b.Position, b.Outward(signB));
            var laid = graph.AddSpan(a, signA, b, signB, span.Look, TrackLimits.Current.RailsFor(curve.Length));
            if (span.Cart is { } kind) carts.Add(kind, graph, laid, laid.Length * 0.5f);
        }
    }

    // The node at a point lying along the line of a direction (an existing one there, else a new one), and the side of it
    // the outward direction leaves on
    private (TrackNode Node, int Sign) NodeFor(Vector3 point, float yaw, float grade, Vector3 outward)
    {
        if (graph.NodeNear(point, JoinBlocks) is { } node && MathF.Abs(Vector3.Dot(node.Direction, outward)) > 0.99f)
            return (node, Vector3.Dot(node.Direction, outward) > 0f ? 1 : -1);
        var made = graph.AddNode(point, yaw, grade);
        return (made, Vector3.Dot(made.Direction, outward) > 0f ? 1 : -1);
    }

    private static Vector3 Direction(float yaw, float grade) =>
        Vector3.Normalize(TrackHeading.Horizontal(yaw) + new Vector3(0f, grade, 0f));
}
