using System.IO;
using System.Numerics;
using VoxelEngine.Networking;

namespace VoxelEngine.Electricity.Net;

/// <summary>
/// The wire form of the wires (<see cref="NetMessage.Wires"/>): a count, then for each change whether it was hung or taken
/// down, its id and, for one hung, its two cells, its item and the points it is tied to. Sent as the changes since the
/// last pump and as the wires of a chunk column. GL-free.
/// </summary>
internal static class WireNetCodec
{
    /// <summary>Most changes one frame may carry.</summary>
    public const int MaxEntries = 4096;

    private const float MaxCoordinate = 4e6f;

    /// <summary>Writes one wire that hangs.</summary>
    public static void WriteHung(PacketWriter writer, WireSpan span)
    {
        writer.Write(true);
        writer.Write(span.Id);
        StationNetCodec.WriteCell(writer, span.A.X, span.A.Y, span.A.Z);
        StationNetCodec.WriteCell(writer, span.B.X, span.B.Y, span.B.Z);
        writer.WriteId(span.ItemId);
        writer.Write(span.Curve.From);
        writer.Write(span.Curve.To);
    }

    /// <summary>Writes one wire that was taken down.</summary>
    public static void WriteGone(PacketWriter writer, int id)
    {
        writer.Write(false);
        writer.Write(id);
    }

    /// <summary>Reads a frame of changes into a client's graph.</summary>
    public static void Apply(PacketReader reader, WireGraph graph)
    {
        var count = reader.ReadInt();
        if (count is < 0 or > MaxEntries) throw new InvalidDataException($"wire count {count}");
        for (var i = 0; i < count; i++)
        {
            var hung = reader.ReadBool();
            var id = reader.ReadInt();
            if (!hung)
            {
                graph.Remove(id);
                continue;
            }
            var (a, b) = (StationNetCodec.ReadCell(reader), StationNetCodec.ReadCell(reader));
            var itemId = reader.ReadId();
            var curve = new WireCurve(ReadPoint(reader), ReadPoint(reader));
            if (id <= 0 || a == b || !(curve.Length <= ElectricConfig.MaxWireBlocks + 1f))
                throw new InvalidDataException("wire out of range");
            graph.Put(new WireSpan(id, a, b, itemId, curve));
        }
    }

    private static Vector3 ReadPoint(PacketReader reader)
    {
        var point = reader.ReadVector3();
        return Vector3.Abs(point) is var far && far.X <= MaxCoordinate && far.Y <= MaxCoordinate && far.Z <= MaxCoordinate
            ? point
            : throw new InvalidDataException("wire point out of range");
    }
}
