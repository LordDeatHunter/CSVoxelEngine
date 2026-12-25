using System.IO;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Networking;

/// <summary>
/// The frames that tell a client what a Lost Garden does, the only writer and reader of their fields. A garden goes as its
/// key (three ints: the grid cell and the set). <see cref="NetMessage.GardenShow"/>: the key, then <c>(byte kind, int index,
/// int player)</c>, the index a doorway's or a space's by the kind. <see cref="NetMessage.GardenScene"/>: the key, then
/// <c>(byte floor, bool playing)</c>. The readers refuse an unknown kind, a negative index and a floor without a symbol gate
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

    public static void WriteScene(PacketWriter writer, (int CellX, int CellZ, int Set) garden, int floor, bool playing)
    {
        WriteKey(writer, garden);
        writer.Write((byte)floor);
        writer.Write(playing);
    }

    public static ((int CellX, int CellZ, int Set) Garden, int Floor, bool Playing) ReadScene(PacketReader reader)
    {
        var garden = ReadKey(reader);
        var floor = reader.ReadByte();
        var playing = reader.ReadBool();
        if (floor is < 1 or > GardenLayout.UpperFloors) throw new InvalidDataException($"garden scene on floor {floor}");
        return (garden, floor, playing);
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
