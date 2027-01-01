using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Railway.Carts;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Railway;

/// <summary>
/// Puts worldgen's track (<see cref="TrackGenerator.Layout"/>) into one world's graph, on the authoritative side: every
/// <see cref="SweepSeconds"/> each loaded chunk column not yet asked gets its generated spans, joined at shared ends to the
/// nodes already there, and is remembered (<see cref="Columns"/>, saved with the track); a span that asks for a cart gets
/// one set down halfway along it. The layout is asked in the background (<see cref="StructureSearches"/>), a batch of
/// columns at a time: at a place nobody has been to it plans whole stations, which takes seconds. Does nothing while no
/// layout is set. Main thread only.
/// </summary>
public sealed class TrackGeneration(TrackGraph graph, CartManager carts)
{
    private const float SweepSeconds = 0.5f;
    private const float JoinBlocks = 0.01f;
    private const int BatchColumns = 64;

    private readonly HashSet<(int X, int Z)> _columns = [];
    private float _clock;
    private bool _asking;

    /// <summary>The chunk columns whose generated track has been laid.</summary>
    public IReadOnlyCollection<(int X, int Z)> Columns => _columns;

    /// <summary>Marks a column as laid (a save restoring it).</summary>
    public void MarkLaid(int cx, int cz) => _columns.Add((cx, cz));

    /// <summary>Asks for the generated track of the loaded columns not laid yet, which <paramref name="searches"/> lays once
    /// it is worked out.</summary>
    public void Update(ChunkManager chunks, StructureSearches searches, float deltaTime)
    {
        if (TrackGenerator.Layout is not { } layout) return;
        _clock -= deltaTime;
        if (_clock > 0f || _asking) return;
        _clock = SweepSeconds;
        var batch = new HashSet<(int X, int Z)>();
        foreach (var chunk in chunks.Chunks.Values)
        {
            var column = ((int)chunk.Position.X, (int)chunk.Position.Z);
            if (_columns.Contains(column) || !batch.Add(column)) continue;
            if (batch.Count == BatchColumns) break;
        }
        if (batch.Count == 0) return;
        _asking = true;
        searches.Run(() => SharedCacheBuilds.RunJoined(() => Ask(layout, batch)), LayAnswers, () => _asking = false);
    }

    private static List<((int X, int Z) Column, IReadOnlyList<GeneratedSpan> Spans)> Ask(
        Func<int, int, IReadOnlyList<GeneratedSpan>> layout, HashSet<(int X, int Z)> batch)
    {
        var answers = new List<((int X, int Z) Column, IReadOnlyList<GeneratedSpan> Spans)>(batch.Count);
        foreach (var column in batch) answers.Add((column, layout(column.X, column.Z)));
        return answers;
    }

    private void LayAnswers(List<((int X, int Z) Column, IReadOnlyList<GeneratedSpan> Spans)> answers)
    {
        _asking = false;
        // A full batch may have left columns over: the next one starts at once
        if (answers.Count == BatchColumns) _clock = 0f;
        foreach (var (column, spans) in answers)
            if (_columns.Add(column)) LayColumn(spans);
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
