using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Saves;

namespace VoxelEngine.Electricity.Saves;

/// <summary>Captures one world's wires and battery charges for its save (<see cref="ElectricSaveData"/>) and restores
/// them. A damaged entry, or a wire of an item that is none anymore, is dropped and counted.</summary>
public static class ElectricSaves
{
    /// <summary>What there is to save, or null when there is nothing.</summary>
    public static ElectricSaveData? Capture(WireGraph graph, BatteryCharges batteries)
    {
        if (graph.Spans.Count == 0 && batteries.All.Count == 0) return null;
        var data = new ElectricSaveData { Wires = [], Batteries = [] };
        foreach (var span in graph.Spans.Values)
            data.Wires.Add(new ElectricSaveData.WireData
            {
                Id = span.Id, A = [span.A.X, span.A.Y, span.A.Z], B = [span.B.X, span.B.Y, span.B.Z],
                Item = SaveNames.NameOf(span.ItemId), From = Of(span.Curve.From), To = Of(span.Curve.To),
            });
        foreach (var (cell, charge) in batteries.All)
            data.Batteries.Add(new ElectricSaveData.BatteryData { Cell = [cell.X, cell.Y, cell.Z], Charge = charge });
        return data;
    }

    /// <summary>Fills an empty world's wires and charges from its save; returns how many entries were dropped.</summary>
    public static int Restore(ElectricSaveData? saved, WireGraph graph, BatteryCharges batteries)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var wire in saved.Wires ?? [])
        {
            if (wire is not { Id: > 0 and var id } || !StationSaveCodec.TryCell(wire.A, out var a) || !StationSaveCodec.TryCell(wire.B, out var b)
                || a == b || graph.Span(id) != null || !SaveNames.TryResolve(wire.Item, out var itemId)
                || ItemRegistry.TryGet(itemId)?.Wire == null || PointOf(wire.From) is not { } from || PointOf(wire.To) is not { } to)
            {
                skipped++;
                continue;
            }
            graph.Put(new WireSpan(id, a, b, itemId, new WireCurve(from, to)));
        }
        foreach (var battery in saved.Batteries ?? [])
            if (battery is { Charge: { } charge } && float.IsFinite(charge) && StationSaveCodec.TryCell(battery.Cell, out var cell))
                batteries.Set(cell, charge);
            else skipped++;
        return skipped;
    }

    private static float[] Of(Vector3 point) => [point.X, point.Y, point.Z];

    private static Vector3? PointOf(float[]? point) =>
        point is { Length: 3 } && float.IsFinite(point[0] + point[1] + point[2]) ? new Vector3(point[0], point[1], point[2]) : null;
}
