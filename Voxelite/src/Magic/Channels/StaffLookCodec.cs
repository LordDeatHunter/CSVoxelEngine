using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Networking;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// The wire form of a <see cref="StaffLook"/>, one per entry of the player list: a bool for a spell ready and, when
/// set, its color as three bytes; then the held channel's <see cref="ChannelForm"/> byte and, for a held one, its color
/// as three bytes, its glow as a byte, its range and its spread as floats and its sprite as a byte; last the charge it
/// holds: its orb count and, when that is not 0, its two colors and its level as a byte. The reader refuses, as
/// <see cref="InvalidDataException"/>, a form it does not know, a range that is not finite or outside
/// 0..<see cref="MaxRangeBlocks"/>, a spread that is not an angle and more orbs than a charge has.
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
        if (look.Channel.IsHeld)
        {
            WriteColor(writer, look.Channel.ColorSrgb);
            writer.Write(ToByte(look.Channel.Glow));
            writer.Write(look.Channel.Range);
            writer.Write(look.Channel.Spread);
            writer.Write(look.Channel.Sprite);
        }
        writer.Write(look.Charge.Orbs);
        if (!look.Charge.IsHeld) return;
        WriteColor(writer, look.Charge.ColorSrgb);
        WriteColor(writer, look.Charge.AccentSrgb);
        writer.Write(ToByte(look.Charge.Level));
    }

    public static StaffLook Read(PacketReader reader)
    {
        Vector3? ready = reader.ReadBool() ? ReadColor(reader) : null;
        var channel = ReadChannel(reader);
        var orbs = reader.ReadByte();
        if (orbs == 0) return new StaffLook(ready, channel);
        if (orbs > SpellChargeConfig.MaxOrbs)
            throw new InvalidDataException($"charge of {orbs} orbs");
        return new StaffLook(ready, channel)
        {
            Charge = new ChargeLook(orbs, ReadColor(reader), ReadColor(reader), reader.ReadByte() / 255f),
        };
    }

    private static ChannelLook ReadChannel(PacketReader reader)
    {
        var form = reader.ReadByte();
        if (form == (byte)ChannelForm.None) return default;
        if (!Enum.IsDefined((ChannelForm)form))
            throw new InvalidDataException($"held channel of unknown form {form}");
        var color = ReadColor(reader);
        var glow = reader.ReadByte() / 255f;
        var range = reader.ReadFloat();
        if (!float.IsFinite(range) || range < 0f || range > MaxRangeBlocks)
            throw new InvalidDataException("held channel with a non-finite or oversized range");
        var spread = reader.ReadFloat();
        if (!float.IsFinite(spread) || spread < 0f || spread > MathF.PI)
            throw new InvalidDataException("held channel with a non-finite or oversized spread");
        return new ChannelLook((ChannelForm)form, color, glow, range) { Spread = spread, Sprite = reader.ReadByte() };
    }

    private static void WriteColor(PacketWriter writer, Vector3 srgb) =>
        writer.Write(ToByte(srgb.X)).Write(ToByte(srgb.Y)).Write(ToByte(srgb.Z));

    private static Vector3 ReadColor(PacketReader reader) =>
        new Vector3(reader.ReadByte(), reader.ReadByte(), reader.ReadByte()) / 255f;

    private static byte ToByte(float unit) => (byte)Math.Clamp((int)MathF.Round(unit * 255f), 0, 255);
}
