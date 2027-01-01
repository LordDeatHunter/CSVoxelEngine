using System;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// When one client is due the next station snapshot (<see cref="NetMessage.StationState"/>). A snapshot carries every
/// station of the world, so it goes out when it changed, a large one less often than a small one, and otherwise only once in a
/// while, or at once after the client predicted something (<see cref="Expect"/>), since it is also what undoes a
/// prediction the server refused. Main thread only.
/// </summary>
internal sealed class StationFeed
{
    private byte[]? _last;
    private double _sentAt;

    /// <summary>The client's mirror may differ from what it was last sent: the next snapshot goes out whatever it holds.</summary>
    internal void Expect() => _last = null;

    internal bool IsDue(byte[] snapshot, double now)
    {
        if (_last == null) return true;
        var waited = now - _sentAt;
        if (waited < snapshot.Length / NetworkConfig.NetStationBytesPerSecond) return false;
        return waited >= NetworkConfig.NetStationRefreshSeconds || !_last.AsSpan().SequenceEqual(snapshot);
    }

    internal void Sent(byte[] snapshot, double now) => (_last, _sentAt) = (snapshot, now);
}
