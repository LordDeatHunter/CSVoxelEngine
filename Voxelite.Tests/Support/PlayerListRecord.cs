using System.Collections.Generic;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking;
using VoxelEngine.Player.Grapple;

namespace VoxelEngine.Tests.Support;

/// <summary>One player of a <see cref="NetMessage.PlayerList"/> as a loopback test reads it: the fields the tests ask
/// about, in the record shape <c>PlayerSessions.BroadcastPlayerList</c> writes.</summary>
internal readonly record struct PlayerListRecord(string Name, NetPlayerFlags Flags, NetPlayerAction Action, bool Dead,
    uint Effects, ushort Bait, (int X, int Y, int Z)? Pour, byte Ledge, StaffLook Staff,
    GrappleLook Grapple, ushort Hook, ushort Glider, (int X, int Y, int Z, int Face)? Tap, int Milked)
{
    /// <summary>Reads a whole player list, the reader standing just past the message byte.</summary>
    public static List<PlayerListRecord> ReadAll(PacketReader reader)
    {
        var count = reader.ReadInt();
        var records = new List<PlayerListRecord>(count);
        for (var i = 0; i < count; i++)
        {
            reader.ReadInt();
            var name = reader.ReadString();
            reader.ReadVector3();
            reader.ReadFloat();
            reader.ReadFloat();
            var flags = (NetPlayerFlags)reader.ReadByte();
            var action = (NetPlayerAction)reader.ReadByte();
            reader.ReadByte();
            for (var slot = 0; slot < VoxelEngine.Player.ArmorLook.IdCount; slot++)
                reader.ReadId();
            reader.ReadId();
            reader.ReadBool();
            reader.ReadId();
            reader.ReadBool();
            var dead = reader.ReadBool();
            var effects = reader.ReadEffectMask();
            var bait = reader.ReadId();
            // What the vessels in hand and in the offhand hold
            for (var hand = 0; hand < 2; hand++)
            {
                reader.ReadMaterial();
                reader.ReadByte();
            }
            (int X, int Y, int Z)? pour = reader.ReadBool() ? StationNetCodec.ReadCell(reader) : null;
            var ledge = reader.ReadByte();
            var staff = StaffLookCodec.Read(reader);
            var grapple = GrappleNetCodec.Read(reader);
            var hook = reader.ReadId();
            var glider = reader.ReadId();
            (int X, int Y, int Z, int Face)? tap = null;
            if (reader.ReadBool())
            {
                var (x, y, z) = StationNetCodec.ReadCell(reader);
                tap = (x, y, z, reader.ReadByte());
            }
            var milked = reader.ReadInt();
            records.Add(new PlayerListRecord(name, flags, action, dead, effects, bait, pour, ledge, staff, grapple,
                hook, glider, tap, milked));
        }
        return records;
    }
}
