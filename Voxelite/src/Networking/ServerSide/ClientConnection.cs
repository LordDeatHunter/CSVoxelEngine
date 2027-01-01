using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// One connected socket: its id and name, its <see cref="OutboundQueue"/>, the last time a frame
/// arrived (written by the reader thread, read by the main thread's idle sweep) and the
/// far-LOD regions queued for it.
/// </summary>
internal sealed class ClientConnection
{
    private readonly OutboundQueue _outbound;
    private Thread? _reader;
    private volatile bool _closing;
    private long _lastInboundAt = Environment.TickCount64;

    internal ClientConnection(TcpClient tcp, int id, ConcurrentQueue<Inbound> inbound)
    {
        Id = id;
        Tcp = tcp;
        Stream = tcp.GetStream();
        Remote = tcp.Client.RemoteEndPoint?.ToString() ?? "?";
        // A failed write queues this connection's removal: safe from any thread, and while Pump walks the client table
        _outbound = new OutboundQueue(tcp, $"net-write-{id}", failure =>
        {
            if (!_closing) Log.Warn($"net: sending to {Name} (#{id}) failed: {failure.Message}");
            inbound.Enqueue(new Inbound(this, null));
        });
    }

    public int Id { get; }
    public TcpClient Tcp { get; }
    public NetworkStream Stream { get; }
    public string Name { get; set; } = "?";
    public bool Hello { get; set; }
    public string Remote { get; }

    /// <summary>Set by <see cref="PlayerSessions.RemoveClient"/>; main thread only.</summary>
    public bool Removed { get; set; }

    /// <summary>The chunks and columns this client waits for (main thread only).</summary>
    internal TerrainRequests Terrain { get; } = new();

    /// <summary>The server clock when this connection last had no room for more of the world (main thread only).</summary>
    internal double BehindAt { get; set; } = double.NegativeInfinity;

    /// <summary>The chunks this client was sent (main thread only).</summary>
    internal HeldChunks Chunks { get; } = new();

    /// <summary>When this client is due a station snapshot (main thread only).</summary>
    internal StationFeed Stations { get; } = new();

    /// <summary>Far-LOD regions queued for this connection (main thread only).</summary>
    internal LodTransferCredit LodLedger { get; } = new();
    internal (int Level, int Rx, int Rz)? LodFailedKey { get; set; }
    internal double LodFailedUntil { get; set; }

    /// <summary><see cref="Environment.TickCount64"/> of the last inbound frame (or the accept).</summary>
    public long LastInboundAt => Volatile.Read(ref _lastInboundAt);

    /// <summary>Reader thread: records that a frame just arrived.</summary>
    public void TouchInbound() => Volatile.Write(ref _lastInboundAt, Environment.TickCount64);

    public void StartReader(Action readLoop)
    {
        _reader = new Thread(() => readLoop()) { IsBackground = true, Name = $"net-read-{Id}" };
        _reader.Start();
    }

    /// <summary>Queues a frame for this client, in order with every other; returns at once.</summary>
    public void Send(byte[] payload) => _outbound.Add(payload, null);

    /// <summary>Queues a frame packed on the connection's writer thread, for work too dear for the server's frame. It may
    /// read only what it was handed: nothing of the live world.</summary>
    public void Send(Func<byte[]> pack) => _outbound.Add(null, pack);

    /// <summary>Bytes queued and not written yet. The streamed world is only added while few wait
    /// (<see cref="StreamRequests"/>), so chat and the players' moves never stand behind a long line of chunks.</summary>
    internal long WaitingBytes => _outbound.WaitingBytes;

    /// <summary>Stops sending; the socket closes once the frames already queued went out.</summary>
    public void Close()
    {
        _closing = true;
        _outbound.Complete();
    }

    /// <summary>Waits for a closed connection's last frames, at most <paramref name="milliseconds"/>.</summary>
    internal void WaitForLastFrames(int milliseconds) => _outbound.Join(milliseconds);
}
