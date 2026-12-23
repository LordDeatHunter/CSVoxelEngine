using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Magic;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.SpellFx"/> frame, the only writer and reader of its fields: <c>(int count)</c>,
/// then per effect <c>(byte kind, Vector3 from, Vector3 to, float size, float speed, byte r, byte g, byte b)</c>.
/// The excepted player never travels: the server leaves that player out when it picks who gets the frame.
/// The reader refuses, as <see cref="InvalidDataException"/>, a count past
/// <see cref="NetworkConfig.NetSpellFxPerBroadcast"/>, an unknown kind, a vector that is not finite and a size
/// or speed that is not finite or outside 0..<see cref="MaxMagnitude"/>.
/// </summary>
public static class SpellFxCodec
{
    /// <summary>The largest size or speed a frame may carry: far past any spell, small enough that a hostile frame cannot ask for millions of sparks.</summary>
    public const float MaxMagnitude = 512f;

    public static void Write(PacketWriter writer, IReadOnlyList<SpellFx> effects)
    {
        writer.Write(effects.Count);
        foreach (var fx in effects)
        {
            writer.Write((byte)fx.Kind);
            writer.Write(fx.From);
            writer.Write(fx.To);
            writer.Write(fx.Size);
            writer.Write(fx.Speed);
            writer.Write(ToByte(fx.ColorSrgb.X));
            writer.Write(ToByte(fx.ColorSrgb.Y));
            writer.Write(ToByte(fx.ColorSrgb.Z));
            writer.Write(fx.CasterId);
            writer.Write(fx.Sprite);
        }
    }

    /// <summary>Reads a frame's effects into <paramref name="into"/> (cleared first).</summary>
    public static void Read(PacketReader reader, List<SpellFx> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > NetworkConfig.NetSpellFxPerBroadcast)
            throw new InvalidDataException($"spell effect frame of {count} effects");
        for (var i = 0; i < count; i++)
        {
            var kind = reader.ReadByte();
            if (kind > (byte)SpellFxKind.Beam)
                throw new InvalidDataException($"spell effect of unknown kind {kind}");
            var from = reader.ReadVector3();
            var to = reader.ReadVector3();
            var size = reader.ReadFloat();
            var speed = reader.ReadFloat();
            if (!IsFinite(from) || !IsFinite(to) || !InRange(size) || !InRange(speed))
                throw new InvalidDataException("spell effect with a non-finite or oversized field");
            var color = new Vector3(reader.ReadByte(), reader.ReadByte(), reader.ReadByte()) / 255f;
            var caster = reader.ReadInt();
            into.Add(new SpellFx((SpellFxKind)kind, from, to, size, speed, color, CasterId: caster) { Sprite = reader.ReadByte() });
        }
    }

    /// <summary>
    /// The effects of <paramref name="queued"/> one player at <paramref name="viewer"/> (server id
    /// <paramref name="playerId"/>) should see: not excepted for that player, and starting (or, for a line or a beam,
    /// ending) within <see cref="NetworkConfig.NetSpellFxRangeBlocks"/>.
    /// </summary>
    public static void SelectFor(IReadOnlyList<SpellFx> queued, int playerId, Vector3 viewer, List<SpellFx> into)
    {
        into.Clear();
        var reach = NetworkConfig.NetSpellFxRangeBlocks * NetworkConfig.NetSpellFxRangeBlocks;
        foreach (var fx in queued)
        {
            if (fx.ExceptPlayerId != 0 && fx.ExceptPlayerId == playerId) continue;
            var near = Vector3.DistanceSquared(viewer, fx.From) < reach
                       || (fx.Kind is SpellFxKind.Line or SpellFxKind.Beam && Vector3.DistanceSquared(viewer, fx.To) < reach);
            if (near) into.Add(fx);
        }
    }

    private static byte ToByte(float unit) => (byte)System.Math.Clamp((int)System.MathF.Round(unit * 255f), 0, 255);

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool InRange(float value) => float.IsFinite(value) && value >= 0f && value <= MaxMagnitude;
}
