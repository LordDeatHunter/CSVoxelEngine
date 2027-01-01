using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Electricity;

/// <summary>
/// The rules of hanging a wire, the same for a client's preview and the server's lay: connector to connector, at most
/// <see cref="ElectricConfig.MaxWireBlocks"/> long, once between the same two, no more than a connector takes, and nothing
/// solid in its line. GL-free.
/// </summary>
public static class WireRules
{
    // A connector's points are filled evenly before a nearer one is used again: what one wire on a point is worth in blocks
    private const float UsedPointPenalty = 0.3f;
    private const float BlockedStep = 0.15f;

    /// <summary>Wire items a wire <paramref name="length"/> blocks long costs.</summary>
    public static int ItemsFor(float length) => Math.Max(1, (int)MathF.Ceiling(length / ElectricConfig.BlocksPerWire - 1e-3f));

    /// <summary>The electric profile of the block at <paramref name="cell"/> when wires hang from it; null for any other
    /// block and for an unloaded cell.</summary>
    public static ElectricProfile? ConnectorAt(ChunkManager chunks, (int X, int Y, int Z) cell, out byte state) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out state) && BlockType.ById[id]?.Electric is { TakesWires: true } profile
            ? profile
            : null;

    /// <summary>The wire from the connector at <paramref name="start"/> to the one at <paramref name="end"/>, and whether it
    /// may be hung. Paying for it is the caller's.</summary>
    public static WirePlan Plan(ChunkManager chunks, WireGraph graph, (int X, int Y, int Z) start, (int X, int Y, int Z) end,
        ushort itemId)
    {
        var from = ConnectorAt(chunks, start, out var fromState);
        var to = ConnectorAt(chunks, end, out var toState);
        if (from == null || to == null)
            return new WirePlan(new WireCurve(MiddleOf(start), MiddleOf(end)), itemId, WireVerdict.NotLoaded);
        var curve = Between(graph, start, from.AttachOf(fromState), end, to.AttachOf(toState));
        var verdict = Judge();
        return new WirePlan(curve with { Taut = verdict == WireVerdict.TooFar }, itemId, verdict);

        WireVerdict Judge()
        {
            if (start == end) return WireVerdict.SameConnector;
            if (graph.Joins(start, end)) return WireVerdict.Duplicate;
            if (graph.TiedTo(start).Count >= from.Wires || graph.TiedTo(end).Count >= to.Wires) return WireVerdict.Full;
            return JudgeLine(chunks, curve, start, end);
        }
    }

    /// <summary>The wire from the connector at <paramref name="start"/> to a bare point, which only the preview shows, drawn taut.</summary>
    public static WirePlan PlanTo(ChunkManager chunks, WireGraph graph, (int X, int Y, int Z) start, Vector3 point, ushort itemId)
    {
        if (ConnectorAt(chunks, start, out var state) is not { } from)
            return new WirePlan(new WireCurve(MiddleOf(start), point), itemId, WireVerdict.NotLoaded);
        var curve = Between(graph, start, from.AttachOf(state), point.BlockCell(), [point - point.Floor()]) with { Taut = true };
        var verdict = JudgeLine(chunks, curve, start, start);
        return new WirePlan(curve, itemId, verdict == WireVerdict.Ok ? WireVerdict.NoConnector : verdict);
    }

    private static WireVerdict JudgeLine(ChunkManager chunks, WireCurve curve, (int X, int Y, int Z) start, (int X, int Y, int Z) end) =>
        curve.Length > ElectricConfig.MaxWireBlocks ? WireVerdict.TooFar
        : IsBlocked(chunks, curve, start, end) ? WireVerdict.Blocked
        : WireVerdict.Ok;

    // The two points the wire is tied to: the nearest pair, passing over a point that has a wire already
    private static WireCurve Between(WireGraph graph, (int X, int Y, int Z) start, Vector3[] from, (int X, int Y, int Z) end, Vector3[] to)
    {
        var best = default(WireCurve);
        var bestScore = float.MaxValue;
        foreach (var a in from)
        foreach (var b in to)
        {
            var curve = new WireCurve(CornerOf(start) + a, CornerOf(end) + b);
            var score = curve.Length + UsedPointPenalty * (UsesOf(graph, start, curve.From) + UsesOf(graph, end, curve.To));
            if (score >= bestScore - 1e-4f) continue;
            (best, bestScore) = (curve, score);
        }
        return best;
    }

    private static int UsesOf(WireGraph graph, (int X, int Y, int Z) cell, Vector3 point)
    {
        var uses = 0;
        foreach (var id in graph.TiedTo(cell))
        {
            var span = graph.Spans[id];
            if (Vector3.DistanceSquared(span.A == cell ? span.Curve.From : span.Curve.To, point) < 1e-4f) uses++;
        }
        return uses;
    }

    // Whether the line passes through a box of a solid block or the space of a museum pedestal; its own two connectors never count
    private static bool IsBlocked(ChunkManager chunks, WireCurve curve, (int X, int Y, int Z) start, (int X, int Y, int Z) end)
    {
        var steps = Math.Max(2, (int)MathF.Ceiling(curve.Length / BlockedStep));
        for (var i = 0; i <= steps; i++)
        {
            var point = curve.PointAt(i / (float)steps);
            var cell = point.BlockCell();
            if (cell == start || cell == end) continue;
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state)) continue;
            if (BlockType.ById[id]?.PlacementRefusal != null) return true;
            if (!BlockType.IsSolidCell(id, state)) continue;
            foreach (var box in BlockShape.BoxesAt(id, chunks, cell.X, cell.Y, cell.Z))
                if (Holds(box, point - CornerOf(cell)))
                    return true;
        }
        return false;
    }

    private static bool Holds(BlockHitbox box, Vector3 p) =>
        p.X >= box.Min.X && p.Y >= box.Min.Y && p.Z >= box.Min.Z && p.X <= box.Max.X && p.Y <= box.Max.Y && p.Z <= box.Max.Z;

    private static Vector3 CornerOf((int X, int Y, int Z) cell) => new(cell.X, cell.Y, cell.Z);

    private static Vector3 MiddleOf((int X, int Y, int Z) cell) => CornerOf(cell) + new Vector3(0.5f);
}
