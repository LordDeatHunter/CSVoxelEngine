using System.Collections.Generic;
using System.IO;
using VoxelEngine.Simulation.Signs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire forms of the sign messages (GL-free): a client's <see cref="NetMessage.SignWrite"/> and the server's
/// <see cref="NetMessage.SignTexts"/>. A count outside 0..<see cref="SignConfig.MaxSigns"/> is a malformed frame
/// (<see cref="InvalidDataException"/>); read lines are always cleaned (<see cref="SignText.Clean"/>).
/// </summary>
public static class SignNetCodec
{
    /// <summary>Writes one sign: its cell, then its <see cref="SignConfig.Lines"/> lines.</summary>
    public static void WriteSign(PacketWriter writer, (int X, int Y, int Z) cell, IReadOnlyList<string> lines)
    {
        StationNetCodec.WriteCell(writer, cell.X, cell.Y, cell.Z);
        for (var i = 0; i < SignConfig.Lines; i++) writer.Write(lines[i]);
    }

    /// <summary>Reads one sign.</summary>
    public static ((int X, int Y, int Z) Cell, string[] Lines) ReadSign(PacketReader reader)
    {
        var cell = StationNetCodec.ReadCell(reader);
        var lines = new string[SignConfig.Lines];
        for (var i = 0; i < lines.Length; i++) lines[i] = reader.ReadString();
        return (cell, SignText.Clean(lines));
    }

    /// <summary>Writes every written sign.</summary>
    public static void WriteAll(PacketWriter writer, IReadOnlyDictionary<(int X, int Y, int Z), string[]> texts)
    {
        writer.Write(texts.Count);
        foreach (var (cell, lines) in texts) WriteSign(writer, cell, lines);
    }

    /// <summary>Reads every written sign.</summary>
    public static Dictionary<(int X, int Y, int Z), string[]> ReadAll(PacketReader reader)
    {
        var count = reader.ReadInt();
        if (count is < 0 or > SignConfig.MaxSigns)
            throw new InvalidDataException($"sign texts of {count}");
        var texts = new Dictionary<(int X, int Y, int Z), string[]>(count);
        for (var i = 0; i < count; i++)
        {
            var (cell, lines) = ReadSign(reader);
            texts[cell] = lines;
        }
        return texts;
    }
}
