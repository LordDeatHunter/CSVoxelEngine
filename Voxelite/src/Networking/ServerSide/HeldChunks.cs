using System.Collections.Generic;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The chunks one client was sent, so it is only told of cell changes it can apply: a chunk it still waits for arrives with
/// every earlier change in it. A chunk the client has since unloaded may stay listed, which only costs bytes; one it may
/// still hold never leaves. Main thread only.
/// </summary>
internal sealed class HeldChunks
{
    private readonly HashSet<(int X, int Y, int Z)> _sent = [];
    private int _trimAt = NetworkConfig.NetHeldChunksTrim;
    private bool _streams;

    internal int Count => _sent.Count;

    /// <summary>The client asked for its first chunk. Until then nothing says what it holds, so it is told everything.</summary>
    internal void StartStreaming() => _streams = true;

    /// <summary>Whether the client may hold chunk (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>).</summary>
    internal bool MayHold(int x, int y, int z) => !_streams || _sent.Contains((x, y, z));

    /// <summary>Records a chunk on its way to the client. A client asks only within its load radius, so what lies
    /// <see cref="NetworkConfig.NetHeldChunksReach"/> from the newest one is long unloaded there and is forgotten.</summary>
    internal void Add(int x, int y, int z)
    {
        _sent.Add((x, y, z));
        if (_sent.Count <= _trimAt) return;
        const long reachSq = (long)NetworkConfig.NetHeldChunksReach * NetworkConfig.NetHeldChunksReach;
        _sent.RemoveWhere(chunk =>
        {
            long dx = chunk.X - x, dy = chunk.Y - y, dz = chunk.Z - z;
            return dx * dx + dy * dy + dz * dz > reachSq;
        });
        // A set that is all near doubles before the next look, so adding stays cheap
        _trimAt = System.Math.Max(NetworkConfig.NetHeldChunksTrim, _sent.Count * 2);
    }
}
