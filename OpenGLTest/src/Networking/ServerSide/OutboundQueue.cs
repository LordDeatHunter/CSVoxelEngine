using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// One connection's outgoing frames, written in order by a thread of its own, so neither a slow peer nor the packing of a
/// chunk ever holds the server's frame. The thread starts with the first frame and closes the socket once the queue is
/// completed and written out, so a message sent just before a kick still arrives.
/// </summary>
internal sealed class OutboundQueue(TcpClient tcp, string name, Action<Exception> fault)
{
    private readonly BlockingCollection<(byte[]? Payload, Func<byte[]>? Pack)> _frames = new(new ConcurrentQueue<(byte[]?, Func<byte[]>?)>());
    private readonly NetworkStream _stream = tcp.GetStream();
    private readonly object _gate = new();
    private Thread? _writer;
    private bool _completed;
    private long _waitingBytes;

    /// <summary>Bytes not written yet, a frame still to be packed counting as
    /// <see cref="NetworkConfig.NetPackedFrameBytes"/>.</summary>
    internal long WaitingBytes => Interlocked.Read(ref _waitingBytes);

    /// <summary>Queues a frame, given as its bytes or as the work that packs them on the writer thread (which must read
    /// nothing the main thread writes). Dropped once the queue is completed.</summary>
    internal void Add(byte[]? payload, Func<byte[]>? pack)
    {
        lock (_gate)
        {
            if (_completed) return;
            Interlocked.Add(ref _waitingBytes, SizeOf(payload));
            _frames.Add((payload, pack));
            if (_writer != null) return;
            _writer = new Thread(WriteLoop) { IsBackground = true, Name = name };
            _writer.Start();
        }
    }

    /// <summary>Takes no more frames; the socket closes once what is queued has gone out, or fails to.</summary>
    internal void Complete()
    {
        lock (_gate)
        {
            if (_completed) return;
            _completed = true;
            _frames.CompleteAdding();
            if (_writer == null) CloseSocket();
        }
    }

    /// <summary>Waits up to <paramref name="milliseconds"/> for a completed queue to be written out.</summary>
    internal void Join(int milliseconds) => _writer?.Join(milliseconds);

    private void WriteLoop()
    {
        try
        {
            foreach (var (payload, pack) in _frames.GetConsumingEnumerable())
            {
                NetFraming.WriteFrame(_stream, payload ?? pack!());
                Interlocked.Add(ref _waitingBytes, -SizeOf(payload));
            }
        }
        catch (Exception e) when (e is System.IO.IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // A failed or timed-out write leaves the stream in an unknown state: nothing more goes out
            fault(e);
        }

        CloseSocket();
    }

    private static long SizeOf(byte[]? payload) => payload?.Length ?? NetworkConfig.NetPackedFrameBytes;

    private void CloseSocket()
    {
        try { tcp.Close(); } catch (SocketException) { }
    }
}
