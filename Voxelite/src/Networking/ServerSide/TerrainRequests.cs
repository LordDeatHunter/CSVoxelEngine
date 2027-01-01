using System.Collections.Generic;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The chunks and columns one client asked for and has not been sent, oldest first (a client asks nearest first). A
/// request still waiting here is not queued twice, nor is one whose answer is still on its way (<see cref="IsOnItsWay"/>),
/// so a client on a slow connection that asks again is sent one answer. Main thread only.
/// </summary>
internal sealed class TerrainRequests
{
    /// <summary>One request: chunk (X, Y, Z), or the terrain of column (X, Z) when <paramref name="Y"/> is null.</summary>
    internal readonly record struct Request(int X, int? Y, int Z);

    private readonly Queue<Request> _queue = new();
    private readonly HashSet<Request> _waiting = [];
    private readonly Dictionary<Request, double> _sentAt = [];
    private double _forgetAt;

    internal int Count => _queue.Count;

    /// <summary>Queues a request; false when it already waits, or so many do that the client's own resend must bring it
    /// back.</summary>
    internal bool Add(Request request)
    {
        if (_queue.Count >= NetworkConfig.NetMaxTerrainRequests || !_waiting.Add(request)) return false;
        _queue.Enqueue(request);
        return true;
    }

    internal bool TryTake(out Request request)
    {
        if (!_queue.TryDequeue(out request)) return false;
        _waiting.Remove(request);
        return true;
    }

    /// <summary>Records that a request was answered at <paramref name="now"/>.</summary>
    internal void NoteSent(Request request, double now)
    {
        _sentAt[request] = now;
        if (now < _forgetAt) return;
        _forgetAt = now + NetworkConfig.NetTerrainRepeatSeconds;
        foreach (var (sent, at) in _sentAt)
            if (now - at >= NetworkConfig.NetTerrainRepeatSeconds)
                _sentAt.Remove(sent);
    }

    /// <summary>Whether a request was answered so lately that on a connection with a backlog the answer cannot be taken
    /// for lost.</summary>
    internal bool IsOnItsWay(Request request, double now) =>
        _sentAt.TryGetValue(request, out var at) && now - at < NetworkConfig.NetTerrainRepeatSeconds;
}
