using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Networking;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// The wire form of a <see cref="StaffLook"/>, one per entry of the player list: a bool for a spell ready and, when
/// set, its color as three bytes; then the held channel's <see cref="ChannelForm"/> byte and, for a held one, its color
/// as three bytes, its glow as a byte and its range as a float. The reader refuses, as
/// <see cref="InvalidDataException"/>, a form it does not know and a range that is not finite or outside
/// 0..<see cref="MaxRangeBlocks"/>.
/// </summary>
public static class StaffLookCodec
{
    /// <summary>The longest channel a frame may carry, in blocks: far past any spell.</summary>
    public const float MaxRangeBlocks = 512f;

    public static void Write(PacketWriter writer, StaffLook look)
    {
        writer.Write(look.ReadyColorSrgb.HasValue);
        if (look.ReadyColorSrgb is { } ready) WriteColor(writer, ready);
        writer.Write((byte)look.Channel.Form);
        if (!look.Channel.IsHeld) return;
        WriteColor(writer, look.Channel.ColorSrgb);
        writer.Write(ToByte(look.Channel.Glow));
        writer.Write(look.Channel.Range);
    }

    public static StaffLook Read(PacketReader reader)
    {
        Vector3? ready = reader.ReadBool() ? ReadColor(reader) : null;
        var form = reader.ReadByte();
        if (form == (byte)ChannelForm.None) return new StaffLook(ready, default);
        if (!Enum.IsDefined((ChannelForm)form))
            throw new InvalidDataException($"held channel of unknown form {form}");
        var color = ReadColor(reader);
        var glow = reader.ReadByte() / 255f;
        var range = reader.ReadFloat();
        if (!float.IsFinite(range) || range < 0f || range > MaxRangeBlocks)
            throw new InvalidDataException("held channel with a non-finite or oversized range");
        return new StaffLook(ready, new ChannelLook((ChannelForm)form, color, glow, range));
    }

    private static void WriteColor(PacketWriter writer, Vector3 srgb) =>
        writer.Write(ToByte(srgb.X)).Write(ToByte(srgb.Y)).Write(ToByte(srgb.Z));

    private static Vector3 ReadColor(PacketReader reader) =>
        new Vector3(reader.ReadByte(), reader.ReadByte(), reader.ReadByte()) / 255f;

    private static byte ToByte(float unit) => (byte)Math.Clamp((int)MathF.Round(unit * 255f), 0, 255);
}
