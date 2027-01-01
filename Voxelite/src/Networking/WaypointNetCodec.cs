using VoxelEngine.Map.Waypoints;

namespace VoxelEngine.Networking;

/// <summary>A shared waypoint on the wire, its only writer and reader: <c>(string name, byte color, int x, int y, int z)</c>,
/// alone in a client's <see cref="NetMessage.WaypointShare"/> and at the end of the <see cref="NetMessage.ChatMessage"/> the
/// server makes of it. Both ends clean what they read (<see cref="WaypointShare.TryClean"/>).</summary>
public static class WaypointNetCodec
{
    public static void Write(PacketWriter writer, in WaypointShare waypoint)
    {
        writer.Write(waypoint.Name);
        writer.Write(waypoint.Color);
        writer.Write(waypoint.X);
        writer.Write(waypoint.Y);
        writer.Write(waypoint.Z);
    }

    /// <summary>Reads one; false when the fields name no waypoint (<see cref="WaypointShare.TryClean"/>).</summary>
    public static bool TryRead(PacketReader reader, out WaypointShare waypoint) =>
        WaypointShare.TryClean(reader.ReadString(), reader.ReadByte(), reader.ReadInt(), reader.ReadInt(), reader.ReadInt(),
            out waypoint);
}
