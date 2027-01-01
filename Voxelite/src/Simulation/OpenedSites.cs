using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Networking;

namespace VoxelEngine.Simulation;

/// <summary>
/// The boxes of one kind of locked structure (<see cref="Chunks.ChunkManager.SiteLock"/>) that have been opened or conquered,
/// as a client keeps them: it has no seed to place a structure with, so the server's station snapshot tells it.
/// </summary>
internal sealed class OpenedSites
{
    private readonly List<((int X, int Y, int Z) Min, (int X, int Y, int Z) Max)> _boxes = [];

    internal int Count => _boxes.Count;

    /// <summary>Whether the cell lies in an opened one.</summary>
    internal bool Holds(int x, int y, int z)
    {
        foreach (var (min, max) in _boxes)
            if (x >= min.X && x <= max.X && y >= min.Y && y <= max.Y && z >= min.Z && z <= max.Z) return true;
        return false;
    }

    /// <summary>Writes the server's boxes (inclusive corners) to the station frame.</summary>
    internal static void Write(PacketWriter writer, IReadOnlyList<((int X, int Y, int Z) Min, (int X, int Y, int Z) Max)> boxes)
    {
        var count = Math.Min(boxes.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        for (var i = 0; i < count; i++)
        {
            var (min, max) = boxes[i];
            StationNetCodec.WriteCell(writer, min.X, min.Y, min.Z);
            StationNetCodec.WriteCell(writer, max.X, max.Y, max.Z);
        }
    }

    /// <summary>Takes a snapshot's boxes in place of its own. An inverted box is refused as malformed.</summary>
    internal void Read(PacketReader reader)
    {
        _boxes.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var min = StationNetCodec.ReadCell(reader);
            var max = StationNetCodec.ReadCell(reader);
            if (max.X < min.X || max.Y < min.Y || max.Z < min.Z) throw new InvalidDataException("site snapshot with an inverted box");
            _boxes.Add((min, max));
        }
    }
}
