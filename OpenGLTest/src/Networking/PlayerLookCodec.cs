using System.Collections.Generic;
using System.IO;
using System.Text;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Networking;

/// <summary>
/// A <see cref="PlayerLook"/> on the wire, its only writer and reader: per <see cref="LookSlot"/> the style id (an int length
/// and that many ASCII bytes), then per <see cref="LookColor"/> three bytes. It ends the <see cref="NetMessage.ClientHello"/>;
/// <see cref="NetMessage.PlayerLooks"/> is <c>(int count)</c> and per player <c>(int id, look)</c>. A style the reader does not
/// have is kept (<see cref="LookStyles.Of"/> shows the slot's default for it); one that is no id at all
/// (<see cref="PlayerLook.IsStyleId"/>) and a negative count are refused as <see cref="InvalidDataException"/>.
/// </summary>
public static class PlayerLookCodec
{
    public static void Write(PacketWriter writer, PlayerLook look)
    {
        foreach (var slot in PlayerLook.Slots) writer.WriteBytes(Encoding.ASCII.GetBytes(look.Style(slot)));
        foreach (var color in PlayerLook.Colors)
        {
            var value = look.Color(color);
            writer.Write(value.R).Write(value.G).Write(value.B);
        }
    }

    public static PlayerLook Read(PacketReader reader)
    {
        var look = PlayerLook.Default;
        foreach (var slot in PlayerLook.Slots)
        {
            var style = Encoding.ASCII.GetString(reader.ReadBytes(PlayerLook.MaxStyleLength));
            if (!PlayerLook.IsStyleId(style)) throw new InvalidDataException($"A look's {slot} style is not an id.");
            look = look.With(slot, style);
        }
        foreach (var color in PlayerLook.Colors)
            look = look.With(color, new Rgba(reader.ReadByte(), reader.ReadByte(), reader.ReadByte()));
        return look;
    }

    /// <summary>Writes the looks of several players, by player id.</summary>
    public static void WriteAll(PacketWriter writer, IReadOnlyCollection<KeyValuePair<int, PlayerLook>> looks)
    {
        writer.Write(looks.Count);
        foreach (var (id, look) in looks)
        {
            writer.Write(id);
            Write(writer, look);
        }
    }

    /// <summary>Reads what <see cref="WriteAll"/> wrote into <paramref name="looks"/>, over what it held for those ids.</summary>
    public static void ReadAll(PacketReader reader, Dictionary<int, PlayerLook> looks)
    {
        var count = reader.ReadInt();
        if (count < 0) throw new InvalidDataException("A negative number of looks.");
        for (var i = 0; i < count; i++)
        {
            var id = reader.ReadInt();
            looks[id] = Read(reader);
        }
    }
}
