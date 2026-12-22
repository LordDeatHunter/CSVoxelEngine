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
    private long _lastInboundAt = Environment.TickCount64;

    internal ClientConnection(TcpClient tcp, int id, ConcurrentQueue<Inbound> inbound)
    {
        Id = id;
        Tcp = tcp;
        Stream = tcp.GetStream();
        Remote = tcp.Client.RemoteEndPoint?.ToString() ?? "?";
        // A failed write queues this connection's removal: safe from any thread, and while Pump walks the client table
        _outbound = new OutboundQueue(tcp, $"net-write-{id}", () => inbound.Enqueue(new Inbound(this, null)));
    }

    public int Id { get; }
    public TcpClient Tcp { get; }
    public NetworkStream Stream { get; }
    public string Name { get; set; } = "?";
    public bool Hello { get; set; }
    public string Remote { get; }

    /// <summary>Set by <see cref="PlayerSessions.RemoveClient"/>; main thread only.</summary>
    public bool Removed { get; set; }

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

    /// <summary>Whether so many frames wait to be written that the client's stream requests are better left to its
    /// resend.</summary>
    internal bool IsBehind => _outbound.Count >= NetworkConfig.NetMaxQueuedFrames;

    /// <summary>Stops sending; the socket closes once the frames already queued went out.</summary>
    public void Close() => _outbound.Complete();

    /// <summary>Waits for a closed connection's last frames, at most <paramref name="milliseconds"/>.</summary>
    internal void WaitForLastFrames(int milliseconds) => _outbound.Join(milliseconds);
}
