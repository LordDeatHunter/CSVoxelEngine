using System;

namespace VoxelEngine.Chunks;

/// <summary>
/// Where one world's raw cell writes are reported: a <see cref="ChunkManager"/> owns one and hands it to every chunk
/// it makes (<see cref="Chunk.WriteHook"/>), so a server observing its own world (<see cref="Written"/>) never hears
/// another world's writes, such as the client world of a player hosting from the game in the same process.
/// </summary>
public sealed class CellWriteHook
{
    /// <summary>Called with every raw cell write (world x, y, z, id, state); null when nobody observes. A server
    /// sets it to journal its writes for its clients.</summary>
    public Action<int, int, int, ushort, byte>? Written { get; set; }

    /// <summary>Called with every raw cell write too, for the world's own track (<c>Railway.TrackWatch</c>), which breaks
    /// a span that loses its ground or gets a block in its way; null on a client, whose track is the server's.</summary>
    public Action<int, int, int, ushort, byte>? Track { get; set; }

    /// <summary>Reports one raw cell write (world x, y, z, id, state) to whoever observes.</summary>
    public void Report(int x, int y, int z, ushort id, byte state)
    {
        Written?.Invoke(x, y, z, id, state);
        Track?.Invoke(x, y, z, id, state);
    }

    /// <summary>Called once with a chunk whose cells changed since the far LOD last read it (see
    /// <see cref="Chunk.TakeLodStale"/>); null when no far-LOD scanner runs (a client), so nothing queues up.</summary>
    public Action<Chunk>? LodStale { get; set; }
}
