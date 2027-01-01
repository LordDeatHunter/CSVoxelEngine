using System.Collections.Generic;
using System.IO;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of <see cref="NetMessage.GardenStatues"/> (GL-free): the count of the statues that differ from how they were
/// carved, then each one's lower cell, held item, sealed flag, head yaw and pitch, and seconds until it breaks (negative
/// while it stands safely). A count out of range, an unknown item or an angle that is no number is a malformed frame
/// (<see cref="InvalidDataException"/>).
/// </summary>
public static class StatueNetCodec
{
    private const float NotCrumbling = -1f;

    public static void Write(PacketWriter writer, IReadOnlyList<StatueChange> changes)
    {
        writer.Write(changes.Count);
        foreach (var change in changes)
        {
            StationNetCodec.WriteCell(writer, change.Cell.X, change.Cell.Y, change.Cell.Z);
            writer.WriteId(change.HeldId);
            writer.Write(change.Sealed);
            writer.Write(change.HeadYaw);
            writer.Write(change.HeadPitch);
            writer.Write(change.CrumbleIn ?? NotCrumbling);
        }
    }

    public static StatueChange[] Read(PacketReader reader)
    {
        var changes = new StatueChange[StationNetCodec.ReadCount(reader)];
        for (var i = 0; i < changes.Length; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var held = BlockTables.RequireAssigned(reader.ReadId());
            var isSealed = reader.ReadBool();
            var yaw = StationNetCodec.ReadFinite(reader);
            var pitch = StationNetCodec.ReadFinite(reader);
            var crumbleIn = StationNetCodec.ReadFinite(reader);
            changes[i] = new StatueChange(cell, held, isSealed, yaw, pitch, crumbleIn < 0f ? null : crumbleIn);
        }
        return changes;
    }
}
