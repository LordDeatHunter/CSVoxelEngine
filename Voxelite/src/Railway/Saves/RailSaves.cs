using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Saves;

namespace VoxelEngine.Railway.Saves;

/// <summary>
/// Captures one world's railway for its save (<see cref="RailSaveData"/>) and restores it: nodes and spans keep their
/// ids, so the carts on them and the switches find them again. A damaged or dangling entry is dropped and counted; a
/// rider is never saved (a world opened again finds its players on their feet).
/// </summary>
public static class RailSaves
{
    /// <summary>The railway as its save holds it; null when there is no track, no cart and no generated column.</summary>
    public static RailSaveData? Capture(TrackGraph graph, CartManager carts, TrackGeneration generated)
    {
        if (graph.Spans.Count == 0 && carts.Carts.Count == 0 && generated.Columns.Count == 0) return null;
        var data = new RailSaveData { Nodes = [], Spans = [], Carts = [], Generated = [] };
        foreach (var node in graph.Nodes.Values)
            data.Nodes.Add(new RailSaveData.NodeData
            {
                Id = node.Id, At = [node.Position.X, node.Position.Y, node.Position.Z], Yaw = node.Yaw, Grade = node.Grade,
                Plus = node.Plus.Count > 1 ? node.Selected(1) : null, Minus = node.Minus.Count > 1 ? node.Selected(-1) : null,
            });
        foreach (var span in graph.Spans.Values)
            data.Spans.Add(new RailSaveData.SpanData
            {
                Id = span.Id, A = span.NodeA, SignA = span.SignA, B = span.NodeB, SignB = span.SignB,
                Look = span.Look == TrackLook.Old ? "old" : "new", Rails = span.Rails,
            });
        foreach (var cart in carts.Carts)
            data.Carts.Add(new RailSaveData.CartData
            {
                Id = cart.Id, Kind = cart.Kind == CartKind.Chest ? "chest" : "plain", Span = cart.SpanId,
                Distance = cart.Distance, Speed = cart.Speed,
                Chest = cart.Chest is { } chest ? ChestSaveCodec.Export(0, 0, 0, chest) : null,
            });
        foreach (var (x, z) in generated.Columns) data.Generated.Add([x, z]);
        return data;
    }

    /// <summary>Fills an empty railway from its save; returns how many entries were dropped.</summary>
    public static int Restore(RailSaveData? saved, TrackGraph graph, CartManager carts, TrackGeneration generated)
    {
        if (saved == null) return 0;
        var skipped = 0;
        var nodes = new Dictionary<int, RailSaveData.NodeData>();
        foreach (var node in saved.Nodes ?? [])
        {
            if (node is not { Id: > 0 and var id, At: { Length: 3 } at, Yaw: { } yaw, Grade: { } grade }
                || !float.IsFinite(at[0] + at[1] + at[2] + yaw + grade))
            {
                skipped++;
                continue;
            }
            graph.PutNode(new TrackNode(id, new Vector3(at[0], at[1], at[2]), yaw, grade));
            nodes[id] = node;
        }
        foreach (var span in saved.Spans ?? [])
        {
            if (span is not { Id: > 0 and var id, A: { } a, SignA: (1 or -1) and var signA, B: { } b, SignB: (1 or -1) and var signB }
                || graph.Node(a) is not { } nodeA || graph.Node(b) is not { } nodeB || nodeA == nodeB)
            {
                skipped++;
                continue;
            }
            var look = span.Look == "old" ? TrackLook.Old : TrackLook.New;
            graph.PutSpan(id, nodeA, signA, nodeB, signB, look, Math.Max(0, span.Rails ?? 0));
        }
        // A node no span kept is dropped with it; a switch keeps the way it was set to
        foreach (var (id, node) in nodes)
        {
            if (graph.Node(id) is not { } restored) continue;
            if (restored.IsBare)
            {
                graph.DropBare(id);
                continue;
            }
            if (node.Plus is { } plus) graph.SetSwitch(id, 1, plus);
            if (node.Minus is { } minus) graph.SetSwitch(id, -1, minus);
        }
        var dropped = new List<string>();
        foreach (var entry in saved.Carts ?? [])
        {
            if (entry is not { Id: > 0 and var id, Span: { } spanId, Distance: { } distance } || graph.Span(spanId) is not { } span
                || !float.IsFinite(distance) || carts.Find(id) != null)
            {
                skipped++;
                continue;
            }
            var cart = new Cart(id, entry.Kind == "chest" ? CartKind.Chest : CartKind.Plain);
            CartMotion.Place(cart, graph, span, Math.Clamp(distance, 0f, span.Length));
            cart.Speed = entry.Speed is { } speed && float.IsFinite(speed) ? Math.Clamp(speed, -RailConfig.MaxSpeed, RailConfig.MaxSpeed) : 0f;
            if (cart.Kind == CartKind.Chest)
                cart.Chest = (entry.Chest != null ? ChestSaveCodec.Import(entry.Chest, dropped) : null)
                             ?? new Simulation.Chests.ChestState(RailConfig.ChestCartSlots);
            carts.Put(cart);
        }
        foreach (var column in saved.Generated ?? [])
            if (column is { Length: 2 }) generated.MarkLaid(column[0], column[1]);
            else skipped++;
        return skipped + dropped.Count;
    }
}
