using System.IO;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Networking;

/// <summary>
/// The frame that tells a client what a Lost Garden does, the only writer and reader of its fields. A garden goes as its
/// key (three ints: the grid cell and the set). <see cref="NetMessage.GardenShow"/>: the key, then <c>(byte kind, int index,
/// int player)</c>, the index a doorway's or a space's by the kind. The reader refuses an unknown kind and a negative index
/// as <see cref="InvalidDataException"/>; an index the garden's layout lacks parses, and shows nothing.
/// </summary>
public static class GardenNetCodec
{
    public static void WriteShow(PacketWriter writer, GardenShow show)
    {
        WriteKey(writer, show.Garden);
        writer.Write((byte)show.Kind);
        writer.Write(show.Index);
        writer.Write(show.Player);
    }

    public static GardenShow ReadShow(PacketReader reader)
    {
        var garden = ReadKey(reader);
        var kind = (GardenShowKind)reader.ReadByte();
        var index = reader.ReadInt();
        var player = reader.ReadInt();
        if (kind > GardenShowKind.VinesFalling) throw new InvalidDataException($"garden show {(byte)kind}");
        if (index < 0) throw new InvalidDataException($"garden show at {index}");
        return new GardenShow(kind, garden, index, player);
    }

    private static void WriteKey(PacketWriter writer, (int CellX, int CellZ, int Set) key)
    {
        writer.Write(key.CellX);
        writer.Write(key.CellZ);
        writer.Write(key.Set);
    }

    private static (int CellX, int CellZ, int Set) ReadKey(PacketReader reader) =>
        (reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
}
