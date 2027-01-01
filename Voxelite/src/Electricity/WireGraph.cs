using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Electricity;

/// <summary>
/// Every wire of one world, by id, with the lookups its readers need: by the connector it is tied to, by the chunk
/// columns it hangs over (what a client is sent with a column) and by the coarse blocks of space it passes through (what a
/// body near a wire asks). GL-free; main thread only.
/// </summary>
public sealed class WireGraph
{
    private const int BucketShift = 2;
    private static readonly List<int> None = [];

    private readonly Dictionary<int, WireSpan> _spans = [];
    private readonly Dictionary<(int X, int Y, int Z), List<int>> _tied = [];
    private readonly Dictionary<(int X, int Z), List<int>> _columns = [];
    private readonly Dictionary<(int X, int Y, int Z), List<int>> _buckets = [];
    private int _nextId = 1;

    /// <summary>Every wire by its id.</summary>
    public IReadOnlyDictionary<int, WireSpan> Spans => _spans;

    /// <summary>Goes up with every change.</summary>
    public int Version { get; private set; }

    /// <summary>Whether changes are kept for the clients (a server's).</summary>
    public bool Journaling { get; set; }

    /// <summary>The changes since the last pump, which clears them.</summary>
    public List<WireChange> Journal { get; } = [];

    /// <summary>The wire <paramref name="id"/>, or null.</summary>
    public WireSpan? Span(int id) => _spans.GetValueOrDefault(id);

    /// <summary>The wires tied to <paramref name="cell"/>.</summary>
    public IReadOnlyList<int> TiedTo((int X, int Y, int Z) cell) => _tied.GetValueOrDefault(cell) ?? None;

    /// <summary>The wires that hang over chunk column (<paramref name="cx"/>, <paramref name="cz"/>).</summary>
    public IReadOnlyList<int> InColumn(int cx, int cz) => _columns.GetValueOrDefault((cx, cz)) ?? None;

    /// <summary>Whether a wire already joins the two cells.</summary>
    public bool Joins((int X, int Y, int Z) a, (int X, int Y, int Z) b) =>
        TiedTo(a).Any(id => _spans[id].Other(a) == b);

    /// <summary>Hangs a new wire.</summary>
    public WireSpan Hang((int X, int Y, int Z) a, (int X, int Y, int Z) b, ushort itemId, WireCurve curve)
    {
        var span = new WireSpan(_nextId, a, b, itemId, curve);
        Put(span);
        if (Journaling) Journal.Add(new WireChange(span.Id, Hung: true));
        return span;
    }

    /// <summary>Puts a wire that already has its id (a save's, a server's), in place of one with the same id.</summary>
    public void Put(WireSpan span)
    {
        if (_spans.TryGetValue(span.Id, out var known))
        {
            if (known == span) return;
            Unlink(known);
        }
        _spans[span.Id] = span;
        _nextId = Math.Max(_nextId, span.Id + 1);
        Add(_tied, span.A, span.Id);
        Add(_tied, span.B, span.Id);
        foreach (var column in ColumnsOf(span)) Add(_columns, column, span.Id);
        foreach (var bucket in BucketsOf(span.Curve)) Add(_buckets, bucket, span.Id);
        Version++;
    }

    /// <summary>Takes a wire down; false when there is none with that id.</summary>
    public bool Remove(int id)
    {
        if (!_spans.TryGetValue(id, out var span)) return false;
        Unlink(span);
        _spans.Remove(id);
        Version++;
        if (Journaling) Journal.Add(new WireChange(id, Hung: false));
        return true;
    }

    /// <summary>Adds to <paramref name="into"/> the id of every wire that may pass within <paramref name="reach"/> of the box
    /// round <paramref name="center"/> (it may name one a little farther off, never miss one).</summary>
    public void Near(Vector3 center, Vector3 halfExtent, float reach, HashSet<int> into)
    {
        if (_buckets.Count == 0) return;
        var (x0, y0, z0) = BucketOf(center - halfExtent - new Vector3(reach));
        var (x1, y1, z1) = BucketOf(center + halfExtent + new Vector3(reach));
        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++)
        for (var z = z0; z <= z1; z++)
            if (_buckets.TryGetValue((x, y, z), out var ids))
                into.UnionWith(ids);
    }

    private void Unlink(WireSpan span)
    {
        Drop(_tied, span.A, span.Id);
        Drop(_tied, span.B, span.Id);
        foreach (var column in ColumnsOf(span)) Drop(_columns, column, span.Id);
        foreach (var bucket in BucketsOf(span.Curve)) Drop(_buckets, bucket, span.Id);
    }

    // The columns of its two connectors, and any it only passes over
    private static HashSet<(int X, int Z)> ColumnsOf(WireSpan span)
    {
        HashSet<(int X, int Z)> columns =
            [(span.A.X >> Chunk.SizeShift, span.A.Z >> Chunk.SizeShift), (span.B.X >> Chunk.SizeShift, span.B.Z >> Chunk.SizeShift)];
        foreach (var point in PointsOf(span.Curve))
        {
            var (x, _, z) = point.BlockCell();
            columns.Add((x >> Chunk.SizeShift, z >> Chunk.SizeShift));
        }
        return columns;
    }

    private static HashSet<(int X, int Y, int Z)> BucketsOf(WireCurve curve) => PointsOf(curve).Select(BucketOf).ToHashSet();

    // Closer together than a body's reach, so no bucket it crosses is missed by more than that
    private static IEnumerable<Vector3> PointsOf(WireCurve curve)
    {
        var steps = curve.Segments * 4;
        for (var i = 0; i <= steps; i++) yield return curve.PointAt(i / (float)steps);
    }

    private static (int X, int Y, int Z) BucketOf(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return (x >> BucketShift, y >> BucketShift, z >> BucketShift);
    }

    private static void Add<TKey>(Dictionary<TKey, List<int>> index, TKey key, int id) where TKey : notnull
    {
        if (!index.TryGetValue(key, out var ids)) index[key] = ids = [];
        ids.Add(id);
    }

    private static void Drop<TKey>(Dictionary<TKey, List<int>> index, TKey key, int id) where TKey : notnull
    {
        if (!index.TryGetValue(key, out var ids)) return;
        ids.Remove(id);
        if (ids.Count == 0) index.Remove(key);
    }
}
