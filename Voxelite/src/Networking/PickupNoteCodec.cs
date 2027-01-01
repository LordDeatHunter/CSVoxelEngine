using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Simulation;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.OwnPickups"/> frame, the only writer and reader of its fields: <c>(int count)</c>, then per
/// note <c>(id item, int count, int total, byte flags)</c> and, when the flags say so, <c>(Vector3 position)</c>. The
/// reader refuses, as <see cref="InvalidDataException"/>, a count past
/// <see cref="NetworkConfig.NetPickupFxPerBroadcast"/> and a position that is not finite.
/// </summary>
public static class PickupNoteCodec
{
    private const byte FirstFlag = 1;
    private const byte PositionFlag = 2;

    public static void Write(PacketWriter writer, IReadOnlyList<PickupNote> notes)
    {
        writer.Write(notes.Count);
        foreach (var note in notes)
        {
            writer.WriteId(note.ItemId);
            writer.Write(note.Count);
            writer.Write(note.Total);
            writer.Write((byte)((note.First ? FirstFlag : 0) | (note.Position != null ? PositionFlag : 0)));
            if (note.Position is { } position) writer.Write(position);
        }
    }

    /// <summary>Reads a frame's notes into <paramref name="into"/> (cleared first).</summary>
    public static void Read(PacketReader reader, List<PickupNote> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > NetworkConfig.NetPickupFxPerBroadcast)
            throw new InvalidDataException($"own pickup frame of {count} notes");
        for (var i = 0; i < count; i++)
        {
            var item = reader.ReadId();
            var gained = reader.ReadInt();
            var total = reader.ReadInt();
            var flags = reader.ReadByte();
            Vector3? position = null;
            if ((flags & PositionFlag) != 0)
            {
                var at = reader.ReadVector3();
                if (!float.IsFinite(at.X) || !float.IsFinite(at.Y) || !float.IsFinite(at.Z))
                    throw new InvalidDataException("own pickup at a non-finite position");
                position = at;
            }
            into.Add(new PickupNote(item, gained, total, (flags & FirstFlag) != 0, position));
        }
    }
}
