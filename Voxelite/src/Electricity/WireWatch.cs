using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Electricity;

/// <summary>
/// Finds the wires that lost a connector, on the authoritative side: every raw cell write (any edit path, a blast, a
/// block that popped; <see cref="CellWriteHook.Track"/>) where a wire is tied marks that cell, and once a frame the marked
/// cells are looked at again. The rest of the wire's way never matters once it hangs. A wire whose connector is not loaded
/// waits. Main thread only.
/// </summary>
internal sealed class WireWatch(WireGraph graph, ChunkManager chunks)
{
    private readonly HashSet<(int X, int Y, int Z)> _marked = [];

    /// <summary>A cell was written: the wires tied to it are judged again.</summary>
    public void OnCellWritten(int x, int y, int z)
    {
        if (graph.TiedTo((x, y, z)).Count > 0) _marked.Add((x, y, z));
    }

    /// <summary>Marks both ends of every wire, for a world that was just opened.</summary>
    public void MarkAll()
    {
        foreach (var span in graph.Spans.Values)
        {
            _marked.Add(span.A);
            _marked.Add(span.B);
        }
    }

    /// <summary>The wires that hang from nothing since the last call; the caller takes them down.</summary>
    public List<WireSpan> TakeFallen()
    {
        if (_marked.Count == 0) return [];
        var fallen = new HashSet<WireSpan>();
        var waiting = new List<(int X, int Y, int Z)>();
        foreach (var cell in _marked)
        {
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out _))
            {
                waiting.Add(cell);
                continue;
            }
            fallen.UnionWith(graph.TiedTo(cell).Select(id => graph.Spans[id]).Where(span => !HangsFrom(span, cell)));
        }
        _marked.Clear();
        _marked.UnionWith(waiting);
        return [.. fallen];
    }

    // Whether a connector still offers the point the wire is tied to (one turned another way does not)
    private bool HangsFrom(WireSpan span, (int X, int Y, int Z) cell)
    {
        if (WireRules.ConnectorAt(chunks, cell, out var state) is not { } connector) return false;
        var tied = (span.A == cell ? span.Curve.From : span.Curve.To) - new Vector3(cell.X, cell.Y, cell.Z);
        return connector.AttachOf(state).Any(point => Vector3.DistanceSquared(point, tied) < 0.01f);
    }
}
