using System;
using System.IO;
using VoxelEngine.Simulation.Dungeons.Readouts;

namespace VoxelEngine.Networking;

/// <summary>
/// The <see cref="NetMessage.DungeonReadout"/> frame, its only writer and reader: a flag byte (0: in no dungeon), then
/// <c>(string theme, string place, row main, row extra, byte door, byte boss, byte keys)</c>, a row being
/// <c>(byte piece, byte done, byte total)</c> and <see cref="NoKeys"/> a dungeon without keys. The reader refuses unknown
/// values, a row with more done than there is and names no dungeon has as <see cref="InvalidDataException"/>; a dungeon
/// this client does not know is let through and shows nothing.
/// </summary>
public static class DungeonReadoutCodec
{
    private const byte NoKeys = byte.MaxValue;
    private const int MaxName = 64;

    public static void Write(PacketWriter writer, DungeonReadout? readout)
    {
        writer.Write(readout != null);
        if (readout is not { } r) return;
        writer.Write(r.Theme);
        writer.Write(r.Place);
        WriteRow(writer, r.Main);
        WriteRow(writer, r.Extra);
        writer.Write((byte)r.Door);
        writer.Write((byte)r.Boss);
        writer.Write(r.Keys is { } keys ? (byte)Math.Clamp(keys, 0, NoKeys - 1) : NoKeys);
    }

    public static DungeonReadout? Read(PacketReader reader)
    {
        if (!reader.ReadBool()) return null;
        string theme = reader.ReadString(), place = reader.ReadString();
        if (theme.Length is 0 or > MaxName || place.Length > MaxName)
            throw new InvalidDataException("dungeon readout with a name no dungeon has");
        DungeonRow main = ReadRow(reader), extra = ReadRow(reader);
        var door = (DungeonDoor)reader.ReadByte();
        var boss = (DungeonBoss)reader.ReadByte();
        if (!Enum.IsDefined(door) || !Enum.IsDefined(boss))
            throw new InvalidDataException($"dungeon readout with door {door} and boss {boss}");
        var keys = reader.ReadByte();
        return new DungeonReadout(theme, place, main, extra, door, boss, keys == NoKeys ? null : keys);
    }

    private static void WriteRow(PacketWriter writer, DungeonRow row)
    {
        writer.Write((byte)row.Piece);
        writer.Write((byte)row.Done);
        writer.Write((byte)row.Total);
    }

    private static DungeonRow ReadRow(PacketReader reader)
    {
        var row = new DungeonRow((DungeonPiece)reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        if (!Enum.IsDefined(row.Piece) || row.Done > row.Total)
            throw new InvalidDataException($"dungeon row of {row.Done}/{row.Total} pieces {row.Piece}");
        return row;
    }
}
