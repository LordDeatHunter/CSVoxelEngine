using System;
using System.Numerics;
using VoxelEngine.Player.Grapple;

namespace VoxelEngine.Networking;

/// <summary>
/// A grappling hook's look (<see cref="GrappleLook"/>) on the wire: its state byte, then its point and rope length while
/// it is out. Ends <see cref="NetMessage.PlayerState"/> (the thrower's report, which the server judges) and each
/// <see cref="NetMessage.PlayerList"/> entry (what the server accepted, which the others draw). A state the reader does
/// not know, or a point that is not finite, reads as no hook.
/// </summary>
public static class GrappleNetCodec
{
    /// <summary>Writes <paramref name="look"/>.</summary>
    public static void Write(PacketWriter writer, GrappleLook look)
    {
        writer.Write((byte)look.State);
        if (!look.IsOut) return;
        writer.Write(look.Point);
        writer.Write(look.RopeLength);
    }

    /// <summary>Reads a look <see cref="Write"/> wrote.</summary>
    public static GrappleLook Read(PacketReader reader)
    {
        var state = (GrappleState)reader.ReadByte();
        if (state == GrappleState.Idle) return GrappleLook.None;
        var point = reader.ReadVector3();
        var rope = reader.ReadFloat();
        if (!Enum.IsDefined(state) || !float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z)
            || !float.IsFinite(rope))
            return GrappleLook.None;
        return new GrappleLook(state, point, Math.Clamp(rope, 0f, 128f));
    }
}
