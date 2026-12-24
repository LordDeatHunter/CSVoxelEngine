using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.Railway;

/// <summary>
/// Breaks the track that loses what it needs, on the authoritative side: every raw cell write (any edit path, a blast, a
/// fluid, a falling block; <see cref="CellWriteHook.Track"/>) near a span marks it, and once a frame each marked span is
/// judged again: a solid block where its rails or a rider go, or too long a stretch with no ground under it
/// (<see cref="TrackRules.Supported"/>), breaks it, giving its rails back where it lay. A span over cells that are not
/// loaded waits. Main thread only.
/// </summary>
internal sealed class TrackWatch(TrackGraph graph, ChunkManager chunks)
{
    private readonly HashSet<int> _marked = [];
    private readonly List<int> _broken = [];

    /// <summary>A cell was written: the spans whose rails pass through it or the cell under it (a rider's headroom), or
    /// that it may hold up from below, are judged again.</summary>
    public void OnCellWritten(int x, int y, int z, ushort id, byte state)
    {
        for (var up = -1; up <= TrackLimits.Current.SupportDepth; up++)
            foreach (var span in graph.SpansIn(x, y + up, z))
                _marked.Add(span);
    }

    /// <summary>The spans that broke since the last call, judged now; the caller takes them out and drops their rails.</summary>
    public IReadOnlyList<int> TakeBroken()
    {
        _broken.Clear();
        if (_marked.Count == 0) return _broken;
        var terrain = TrackTerrain.Of(chunks);
        foreach (var id in _marked)
        {
            if (graph.Span(id) is not { } span) continue;
            if (Breaks(span, terrain)) _broken.Add(id);
        }
        _marked.Clear();
        return _broken;
    }

    // Blocked where its rails or a rider go, or left without ground; a span over unloaded cells is left standing
    private static bool Breaks(TrackSpan span, TrackTerrain terrain)
    {
        var curve = span.Curve;
        for (var i = 0; i <= curve.Segments; i++)
        {
            var (x, y, z) = (curve.Sample(i) + new System.Numerics.Vector3(0f, TrackRules.ClearanceLift, 0f)).BlockCell();
            if (terrain.Solid(x, y, z) == true || terrain.Solid(x, y + 1, z) == true) return true;
        }
        return TrackRules.Supported(curve, terrain, TrackLimits.Current) == false;
    }
}
