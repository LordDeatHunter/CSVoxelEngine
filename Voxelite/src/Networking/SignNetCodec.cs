using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Simulation.Signs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire forms of the sign messages (GL-free): a client's <see cref="NetMessage.SignWrite"/> and the server's
/// <see cref="NetMessage.SignTexts"/>. A count outside 0..<see cref="SignConfig.MaxSigns"/> or an unknown alignment is a malformed frame
/// (<see cref="InvalidDataException"/>); read lines are always cleaned (<see cref="SignText.Clean"/>).
/// </summary>
public static class SignNetCodec
{
    /// <summary>Writes one sign: its cell, its alignment, then its <see cref="SignConfig.Lines"/> lines.</summary>
    public static void WriteSign(PacketWriter writer, (int X, int Y, int Z) cell, SignWriting writing)
    {
        StationNetCodec.WriteCell(writer, cell.X, cell.Y, cell.Z);
        writer.Write((byte)writing.Align);
        for (var i = 0; i < SignConfig.Lines; i++) writer.Write(writing.Lines[i]);
    }

    /// <summary>Reads one sign.</summary>
    public static ((int X, int Y, int Z) Cell, SignWriting Writing) ReadSign(PacketReader reader)
    {
        var cell = StationNetCodec.ReadCell(reader);
        var align = (SignAlign)reader.ReadByte();
        if (!Enum.IsDefined(align)) throw new InvalidDataException($"sign alignment {(byte)align}");
        var lines = new string[SignConfig.Lines];
        for (var i = 0; i < lines.Length; i++) lines[i] = reader.ReadString();
        return (cell, new SignWriting(SignText.Clean(lines), align));
    }

    /// <summary>Writes every written sign.</summary>
    public static void WriteAll(PacketWriter writer, IReadOnlyDictionary<(int X, int Y, int Z), SignWriting> texts)
    {
        writer.Write(texts.Count);
        foreach (var (cell, writing) in texts) WriteSign(writer, cell, writing);
    }

    /// <summary>Reads every written sign.</summary>
    public static Dictionary<(int X, int Y, int Z), SignWriting> ReadAll(PacketReader reader)
    {
        var count = reader.ReadInt();
        if (count is < 0 or > SignConfig.MaxSigns)
            throw new InvalidDataException($"sign texts of {count}");
        var texts = new Dictionary<(int X, int Y, int Z), SignWriting>(count);
        for (var i = 0; i < count; i++)
        {
            var (cell, writing) = ReadSign(reader);
            texts[cell] = writing;
        }
        return texts;
    }
}
