using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of <see cref="NetMessage.GardenPuzzles"/> (GL-free): every puzzle somebody touched, as its save remembers
/// it (<see cref="GardenPuzzleState"/>). A count or a state past its bound is a malformed frame
/// (<see cref="InvalidDataException"/>); bytes the puzzle itself cannot have are its own to refuse.
/// </summary>
public static class GardenPuzzleNetCodec
{
    /// <summary>The most bytes one puzzle's state may take.</summary>
    internal const int MaxStateBytes = 256;

    public static void Write(PacketWriter writer, IReadOnlyList<GardenPuzzleState> states)
    {
        var count = Math.Min(states.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        for (var i = 0; i < count; i++)
        {
            var (garden, room, kind, state) = states[i];
            StationNetCodec.WriteCell(writer, garden.CellX, garden.Set, garden.CellZ);
            writer.Write(room);
            writer.Write(kind);
            writer.WriteBytes(state);
        }
    }

    public static List<GardenPuzzleState> Read(PacketReader reader)
    {
        var count = StationNetCodec.ReadCount(reader);
        var states = new List<GardenPuzzleState>(count);
        for (var i = 0; i < count; i++)
        {
            var (cellX, set, cellZ) = StationNetCodec.ReadCell(reader);
            var room = reader.ReadInt();
            var kind = reader.ReadString();
            states.Add(new GardenPuzzleState((cellX, cellZ, set), room, kind, reader.ReadBytes(MaxStateBytes)));
        }
        return states;
    }
}
