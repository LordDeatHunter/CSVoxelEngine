using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Railway;

/// <summary>
/// The track of one world, beside its blocks: <see cref="TrackNode"/>s joined by curved <see cref="TrackSpan"/>s. Track
/// crosses cells at any angle and fills none of them; the graph indexes the cells its rails pass through
/// (<see cref="SpansIn"/>, which a placement asks before it fills one) and the chunk columns each span reaches
/// (<see cref="SpansInColumn"/>, which the renderer and the stream to clients walk). The authoritative side
/// (singleplayer, the server) owns the ids and records every change in <see cref="Journal"/> for its clients; a
/// client builds the same graph from what it is sent (<see cref="PutNode"/>, <see cref="PutSpan"/>). Main thread only.
/// GL-free.
/// </summary>
public sealed class TrackGraph
{
    /// <summary>How high above a span's bed its rails are taken to reach when the cells they pass through are found.</summary>
    public const float BodyLift = 0.2f;

    private readonly Dictionary<int, TrackNode> _nodes = [];
    private readonly Dictionary<int, TrackSpan> _spans = [];
    private readonly Dictionary<(int X, int Y, int Z), List<int>> _cells = [];
    private readonly Dictionary<(int X, int Z), List<int>> _columns = [];
    private readonly Dictionary<int, (int X, int Y, int Z)[]> _cellsOf = [];
    private readonly Dictionary<int, (int X, int Z)[]> _columnsOf = [];
    private int _nextId = 1;

    /// <summary>Every node by id.</summary>
    public IReadOnlyDictionary<int, TrackNode> Nodes => _nodes;

    /// <summary>Every span by id.</summary>
    public IReadOnlyDictionary<int, TrackSpan> Spans => _spans;

    /// <summary>Counts every change, so a cache keyed on it (the renderer's) knows when to rebuild.</summary>
    public int Version { get; private set; }

    /// <summary>The changes since the server last drained them (<see cref="TrackChange"/>); authoritative worlds only
    /// fill it.</summary>
    public List<TrackChange> Journal { get; } = [];

    /// <summary>Whether this graph records its changes for clients (the server's).</summary>
    public bool Journaling { get; set; }

    /// <summary>The node with <paramref name="id"/>, or null.</summary>
    public TrackNode? Node(int id) => _nodes.GetValueOrDefault(id);

    /// <summary>The span with <paramref name="id"/>, or null.</summary>
    public TrackSpan? Span(int id) => _spans.GetValueOrDefault(id);

    /// <summary>Makes a new node (authoritative side).</summary>
    public TrackNode AddNode(Vector3 position, float yaw, float grade) => PutNode(new TrackNode(_nextId++, position, yaw, grade));

    /// <summary>Adds a node with the id it was given (a client mirroring, a save restoring), keeping a node that is already
    /// there.</summary>
    public TrackNode PutNode(TrackNode node)
    {
        if (_nodes.TryGetValue(node.Id, out var known)) return known;
        _nodes[node.Id] = node;
        _nextId = Math.Max(_nextId, node.Id + 1);
        return node;
    }

    /// <summary>
    /// Lays a new span from <paramref name="a"/> (leaving it on side <paramref name="signA"/>) to <paramref name="b"/>
    /// (leaving it into the span on side <paramref name="signB"/>), authoritative side.
    /// </summary>
    public TrackSpan AddSpan(TrackNode a, int signA, TrackNode b, int signB, TrackLook look, int rails) =>
        PutSpan(_nextId++, a, signA, b, signB, look, rails);

    /// <summary>Adds a span with the id it was given (a client mirroring, a save restoring); one already there is kept.</summary>
    public TrackSpan PutSpan(int id, TrackNode a, int signA, TrackNode b, int signB, TrackLook look, int rails)
    {
        if (_spans.TryGetValue(id, out var known)) return known;
        var curve = new TrackCurve(a.Position, a.Outward(signA), b.Position, b.Outward(signB));
        var span = new TrackSpan(id, a.Id, signA, b.Id, signB, look, curve, rails);
        _spans[id] = span;
        _nextId = Math.Max(_nextId, id + 1);
        a.Side(signA).Add(id);
        b.Side(signB).Add(id);
        Index(span);
        Version++;
        if (Journaling) Journal.Add(TrackChange.Added(span));
        return span;
    }

    /// <summary>Takes a span out, and either end node left with no span. False when there is none with that id.</summary>
    public bool RemoveSpan(int id)
    {
        if (!_spans.Remove(id, out var span)) return false;
        Detach(span.NodeA, span.SignA, id);
        Detach(span.NodeB, span.SignB, id);
        Unindex(span);
        Version++;
        if (Journaling) Journal.Add(TrackChange.Removed(id));
        return true;
    }

    /// <summary>Sets the switch on side <paramref name="sign"/> of a node to a span of that side.</summary>
    public bool SetSwitch(int nodeId, int sign, int spanId)
    {
        if (Node(nodeId) is not { } node || !node.Side(sign).Contains(spanId) || node.Selected(sign) == spanId) return false;
        node.Select(sign, spanId);
        Version++;
        if (Journaling) Journal.Add(TrackChange.Switched(nodeId, sign, spanId));
        return true;
    }

    /// <summary>Drops a node no span uses (a save restoring one whose spans were lost).</summary>
    public void DropBare(int nodeId)
    {
        if (Node(nodeId) is { IsBare: true }) _nodes.Remove(nodeId);
    }

    /// <summary>Forgets everything (a client leaving a server).</summary>
    public void Clear()
    {
        _nodes.Clear();
        _spans.Clear();
        _cells.Clear();
        _columns.Clear();
        _cellsOf.Clear();
        _columnsOf.Clear();
        Journal.Clear();
        Version++;
    }

    /// <summary>The spans whose rails pass through a cell (empty for none).</summary>
    public IReadOnlyList<int> SpansIn(int x, int y, int z) =>
        _cells.TryGetValue((x, y, z), out var list) ? list : Array.Empty<int>();

    /// <summary>The spans that reach into a chunk column (empty for none).</summary>
    public IReadOnlyList<int> SpansInColumn(int cx, int cz) =>
        _columns.TryGetValue((cx, cz), out var list) ? list : Array.Empty<int>();

    /// <summary>The cells a span's rails pass through.</summary>
    public IReadOnlyList<(int X, int Y, int Z)> CellsOf(int spanId) =>
        _cellsOf.TryGetValue(spanId, out var cells) ? cells : Array.Empty<(int, int, int)>();

    /// <summary>The chunk columns a span reaches into.</summary>
    public IReadOnlyList<(int X, int Z)> ColumnsOf(int spanId) =>
        _columnsOf.TryGetValue(spanId, out var columns) ? columns : Array.Empty<(int, int)>();

    /// <summary>The node nearest to <paramref name="point"/> within <paramref name="radius"/> blocks, or null.</summary>
    public TrackNode? NodeNear(Vector3 point, float radius)
    {
        TrackNode? best = null;
        var bestDistance = radius;
        foreach (var node in _nodes.Values)
        {
            var distance = Vector3.Distance(node.Position, point);
            if (distance > bestDistance) continue;
            bestDistance = distance;
            best = node;
        }
        return best;
    }

    /// <summary>
    /// The span a ray from <paramref name="eye"/> along unit <paramref name="aim"/> first passes within
    /// <paramref name="radius"/> of (at most <paramref name="reach"/> blocks out), with the distance along the ray and
    /// along the span. False when it passes none.
    /// </summary>
    public bool Pick(Vector3 eye, Vector3 aim, float reach, float radius, out TrackSpan span, out float rayDistance,
        out float spanDistance)
    {
        span = null!;
        rayDistance = reach;
        spanDistance = 0f;
        var found = false;
        var nearest = float.PositiveInfinity;
        var (ex, ez) = ((int)MathF.Floor(eye.X) >> Chunk.SizeShift, (int)MathF.Floor(eye.Z) >> Chunk.SizeShift);
        var columns = (int)MathF.Ceiling(reach / Chunk.Size) + 1;
        var seen = new HashSet<int>();
        for (var cx = ex - columns; cx <= ex + columns; cx++)
        for (var cz = ez - columns; cz <= ez + columns; cz++)
        foreach (var id in SpansInColumn(cx, cz))
        {
            if (!seen.Add(id) || Span(id) is not { } candidate) continue;
            var curve = candidate.Curve;
            for (var i = 0; i <= curve.Segments; i++)
            {
                var point = curve.Sample(i) + new Vector3(0f, BodyLift * 0.5f, 0f);
                var along = Vector3.Dot(point - eye, aim);
                if (along < 0f || along >= reach) continue;
                var apart = Vector3.DistanceSquared(eye + aim * along, point);
                if (apart > radius * radius) continue;
                // The nearest span is taken, at its point closest to the aim
                if (along < rayDistance)
                {
                    if (span != candidate) nearest = float.PositiveInfinity;
                    found = true;
                    span = candidate;
                    rayDistance = along;
                }
                if (span != candidate || apart >= nearest) continue;
                nearest = apart;
                spanDistance = curve.Length * i / curve.Segments;
            }
        }
        return found;
    }

    private void Detach(int nodeId, int sign, int spanId)
    {
        if (Node(nodeId) is not { } node) return;
        node.Side(sign).Remove(spanId);
        if (node.IsBare) _nodes.Remove(nodeId);
    }

    private void Index(TrackSpan span)
    {
        var cells = new HashSet<(int X, int Y, int Z)>();
        var columns = new HashSet<(int X, int Z)>();
        var curve = span.Curve;
        for (var i = 0; i <= curve.Segments; i++)
        {
            var point = curve.Sample(i);
            var cell = (point + new Vector3(0f, BodyLift, 0f)).BlockCell();
            cells.Add(cell);
            columns.Add((cell.X >> Chunk.SizeShift, cell.Z >> Chunk.SizeShift));
        }
        _cellsOf[span.Id] = [.. cells];
        _columnsOf[span.Id] = [.. columns];
        foreach (var cell in cells) ListAt(_cells, cell).Add(span.Id);
        foreach (var column in columns) ListAt(_columns, column).Add(span.Id);
    }

    private void Unindex(TrackSpan span)
    {
        if (_cellsOf.Remove(span.Id, out var cells))
            foreach (var cell in cells) Drop(_cells, cell, span.Id);
        if (_columnsOf.Remove(span.Id, out var columns))
            foreach (var column in columns) Drop(_columns, column, span.Id);
    }

    private static List<int> ListAt<TKey>(Dictionary<TKey, List<int>> map, TKey key) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        return list;
    }

    private static void Drop<TKey>(Dictionary<TKey, List<int>> map, TKey key, int id) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list)) return;
        list.Remove(id);
        if (list.Count == 0) map.Remove(key);
    }
}
