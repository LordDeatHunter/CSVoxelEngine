using System.Collections.Generic;
using System.IO;
using System.Text;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Networking;

/// <summary>
/// A <see cref="PlayerLook"/> on the wire, its only writer and reader: per <see cref="LookSlot"/> the style id (an int length
/// and that many ASCII bytes), then per <see cref="LookColor"/> a byte, 1 followed by the three of a picked color or 0 for the
/// worn piece's own, then a byte each for the body, the bust, the eyewear's side and the closed eye (0 for none, else its side
/// after it). It ends the <see cref="NetMessage.ClientHello"/>;
/// <see cref="NetMessage.PlayerLooks"/> is <c>(int count)</c> and per player <c>(int id, look)</c>. A style the reader does not
/// have is kept (<see cref="LookStyles.Of"/> shows the slot's default for it); one that is no id at all
/// (<see cref="PlayerLook.IsStyleId"/>), a byte out of its range and a negative count are refused as <see cref="InvalidDataException"/>.
/// </summary>
public static class PlayerLookCodec
{
    public static void Write(PacketWriter writer, PlayerLook look)
    {
        foreach (var slot in PlayerLook.Slots) writer.WriteBytes(Encoding.ASCII.GetBytes(look.Style(slot)));
        foreach (var color in PlayerLook.Colors)
        {
            var picked = look.Picked(color);
            writer.Write((byte)(picked == null ? 0 : 1));
            if (picked is { } value) writer.Write(value.R).Write(value.G).Write(value.B);
        }
        writer.Write((byte)look.Body).Write((byte)look.PickedBust).Write((byte)look.EyewearSide)
            .Write((byte)(look.ClosedEye is { } closed ? (byte)closed + 1 : 0));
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
        {
            Rgba? picked = ReadUpTo(reader, 1) == 0 ? null : new Rgba(reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            look = look.With(color, picked);
        }
        look = look.With((BodyType)ReadUpTo(reader, (byte)BodyType.Female)).WithBust(ReadUpTo(reader, PlayerLook.MaxBust))
            .With((LookSide)ReadUpTo(reader, (byte)LookSide.Left));
        var closed = ReadUpTo(reader, (byte)LookSide.Left + 1);
        return look.WithClosedEye(closed == 0 ? null : (LookSide)(closed - 1));
    }

    private static byte ReadUpTo(PacketReader reader, byte max)
    {
        var value = reader.ReadByte();
        return value <= max ? value : throw new InvalidDataException("A look holds a value out of its range.");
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
