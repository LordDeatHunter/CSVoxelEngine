using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of the spell bodies near a player (<see cref="NetMessage.SpellBodies"/>): a count byte, then per
/// body its id, its sprite byte, its position and velocity, its radius, its color as three bytes and its
/// <see cref="SpellBodyShape"/> byte. The reader refuses, as <see cref="InvalidDataException"/>, a non-finite position
/// or velocity and a radius that is not a body's (0..<see cref="MaxRadius"/>); a shape this build does not know is
/// kept as its byte and drawn as nothing.
/// </summary>
public static class SpellBodiesCodec
{
    /// <summary>The largest radius a frame may carry, in blocks.</summary>
    public const float MaxRadius = 16f;

    /// <summary>The bodies of <paramref name="all"/> within <see cref="CircleCastConfig.BodyNetRangeBlocks"/> of
    /// <paramref name="viewer"/>, at most 255.</summary>
    public static void SelectFor(IReadOnlyList<SpellBodyView> all, Vector3 viewer, List<SpellBodyView> into)
    {
        into.Clear();
        var reach = CircleCastConfig.BodyNetRangeBlocks * CircleCastConfig.BodyNetRangeBlocks;
        foreach (var body in all)
            if (into.Count < byte.MaxValue && Vector3.DistanceSquared(viewer, body.Position) < reach)
                into.Add(body);
    }

    public static void Write(PacketWriter writer, IReadOnlyList<SpellBodyView> bodies)
    {
        writer.Write((byte)bodies.Count);
        foreach (var body in bodies)
        {
            writer.Write(body.Id);
            writer.Write(body.Sprite);
            writer.Write(body.Position);
            writer.Write(body.Velocity);
            writer.Write(body.Radius);
            writer.Write(ToByte(body.ColorSrgb.X)).Write(ToByte(body.ColorSrgb.Y)).Write(ToByte(body.ColorSrgb.Z));
            writer.Write((byte)body.Shape);
        }
    }

    public static void Read(PacketReader reader, List<SpellBodyView> into)
    {
        into.Clear();
        var count = reader.ReadByte();
        for (var i = 0; i < count; i++)
        {
            var id = reader.ReadInt();
            var sprite = reader.ReadByte();
            var position = reader.ReadVector3();
            var velocity = reader.ReadVector3();
            var radius = reader.ReadFloat();
            if (!IsFinite(position) || !IsFinite(velocity) || !float.IsFinite(radius) || radius < 0f || radius > MaxRadius)
                throw new InvalidDataException("spell body with a non-finite or oversized field");
            var color = new Vector3(reader.ReadByte(), reader.ReadByte(), reader.ReadByte()) / 255f;
            into.Add(new SpellBodyView(id, sprite, position, velocity, radius, color, (SpellBodyShape)reader.ReadByte()));
        }
    }

    private static byte ToByte(float unit) => (byte)Math.Clamp((int)MathF.Round(unit * 255f), 0, 255);

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
