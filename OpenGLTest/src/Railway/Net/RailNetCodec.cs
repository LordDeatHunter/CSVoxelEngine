using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway.Net;

/// <summary>
/// The railway's two server-to-client frames. <see cref="NetMessage.RailTrack"/> is a list of track changes: a span put
/// (with both end nodes and their switch ways, so a client can place it alone: the spans of each column a client asks for
/// and every span laid), a span removed, a switch turned. <see cref="NetMessage.RailCarts"/> is every cart near the
/// player as <see cref="CartSnapshot"/>s, sent at the entity pace. A client applies the track to its mirrored graph
/// (<see cref="Apply"/>) and the carts to its <see cref="CartManager"/>. GL-free.
/// </summary>
public static class RailNetCodec
{
    /// <summary>The most entries one frame carries.</summary>
    public const int MaxEntries = 4096;

    private const float MaxCoordinate = 3.0e7f;

    /// <summary>Writes one put span (its nodes and their switch ways along).</summary>
    public static void WritePut(PacketWriter writer, TrackGraph graph, TrackSpan span)
    {
        writer.Write((byte)TrackChangeKind.Added);
        writer.Write(span.Id);
        writer.Write((byte)span.Look);
        writer.Write(span.Rails);
        WriteEnd(writer, graph.Node(span.NodeA)!, span.SignA);
        WriteEnd(writer, graph.Node(span.NodeB)!, span.SignB);
    }

    /// <summary>Writes one change from the server's journal; a put whose span is gone again is skipped (false).</summary>
    public static bool WriteChange(PacketWriter writer, TrackGraph graph, in TrackChange change)
    {
        switch (change.Kind)
        {
            case TrackChangeKind.Added:
                if (graph.Span(change.Id) is not { } span) return false;
                WritePut(writer, graph, span);
                return true;
            case TrackChangeKind.Removed:
                writer.Write((byte)TrackChangeKind.Removed);
                writer.Write(change.Id);
                return true;
            default:
                writer.Write((byte)TrackChangeKind.Switched);
                writer.Write(change.Id);
                writer.Write(change.Sign > 0);
                writer.Write(change.Span);
                return true;
        }
    }

    /// <summary>Reads a frame of changes (its count first) into a client's graph; a cart whose span left it is the next
    /// carts snapshot's to drop.</summary>
    public static void Apply(PacketReader reader, TrackGraph graph)
    {
        var count = reader.ReadInt();
        if (count < 0 || count > MaxEntries) throw new InvalidDataException($"rail track count {count}");
        for (var i = 0; i < count; i++)
        {
            var kind = (TrackChangeKind)reader.ReadByte();
            switch (kind)
            {
                case TrackChangeKind.Added:
                {
                    var id = reader.ReadInt();
                    var look = reader.ReadByte() == (byte)TrackLook.Old ? TrackLook.Old : TrackLook.New;
                    var rails = reader.ReadInt();
                    var (a, signA, plusA, minusA) = ReadEnd(reader, graph);
                    var (b, signB, plusB, minusB) = ReadEnd(reader, graph);
                    if (a == b || id <= 0) throw new InvalidDataException("rail span joins a node to itself");
                    graph.PutSpan(id, a, signA, b, signB, look, Math.Max(0, rails));
                    Select(graph, a, plusA, minusA);
                    Select(graph, b, plusB, minusB);
                    break;
                }
                case TrackChangeKind.Removed:
                    graph.RemoveSpan(reader.ReadInt());
                    break;
                case TrackChangeKind.Switched:
                {
                    var node = reader.ReadInt();
                    var sign = reader.ReadBool() ? 1 : -1;
                    graph.SetSwitch(node, sign, reader.ReadInt());
                    break;
                }
                default:
                    throw new InvalidDataException($"unknown rail change {(byte)kind}");
            }
        }
    }

    /// <summary>Writes a carts snapshot.</summary>
    public static void WriteCarts(PacketWriter writer, IReadOnlyList<CartSnapshot> carts)
    {
        writer.Write(carts.Count);
        foreach (var cart in carts)
        {
            writer.Write(cart.Id);
            writer.Write((byte)cart.Kind);
            writer.Write(cart.SpanId);
            writer.Write(cart.Distance);
            writer.Write(cart.Speed);
            writer.Write(cart.Rider);
        }
    }

    /// <summary>Reads a carts snapshot into <paramref name="into"/> (cleared first).</summary>
    public static void ReadCarts(PacketReader reader, List<CartSnapshot> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > MaxEntries) throw new InvalidDataException($"rail cart count {count}");
        for (var i = 0; i < count; i++)
        {
            var id = reader.ReadInt();
            var kind = reader.ReadByte() == (byte)CartKind.Chest ? CartKind.Chest : CartKind.Plain;
            var span = reader.ReadInt();
            var distance = reader.ReadFloat();
            var speed = reader.ReadFloat();
            var rider = reader.ReadInt();
            if (!float.IsFinite(distance) || !float.IsFinite(speed)) throw new InvalidDataException("rail cart is not finite");
            into.Add(new CartSnapshot(id, kind, span, distance, Math.Clamp(speed, -RailConfig.MaxSpeed, RailConfig.MaxSpeed), rider));
        }
    }

    private static void WriteEnd(PacketWriter writer, TrackNode node, int sign)
    {
        writer.Write(node.Id);
        writer.Write(node.Position);
        writer.Write(node.Yaw);
        writer.Write(node.Grade);
        writer.Write(sign > 0);
        writer.Write(node.Plus.Count > 1 ? node.Selected(1) : 0);
        writer.Write(node.Minus.Count > 1 ? node.Selected(-1) : 0);
    }

    private static (TrackNode Node, int Sign, int Plus, int Minus) ReadEnd(PacketReader reader, TrackGraph graph)
    {
        var id = reader.ReadInt();
        var position = reader.ReadVector3();
        var yaw = reader.ReadFloat();
        var grade = reader.ReadFloat();
        var sign = reader.ReadBool() ? 1 : -1;
        var plus = reader.ReadInt();
        var minus = reader.ReadInt();
        if (id <= 0 || !float.IsFinite(position.X + position.Y + position.Z + yaw + grade)
            || MathF.Abs(position.X) > MaxCoordinate || MathF.Abs(position.Y) > MaxCoordinate || MathF.Abs(position.Z) > MaxCoordinate)
            throw new InvalidDataException("rail node out of range");
        return (graph.PutNode(new TrackNode(id, position, yaw, grade)), sign, plus, minus);
    }

    private static void Select(TrackGraph graph, TrackNode node, int plus, int minus)
    {
        if (plus != 0) graph.SetSwitch(node.Id, 1, plus);
        if (minus != 0) graph.SetSwitch(node.Id, -1, minus);
    }
}
