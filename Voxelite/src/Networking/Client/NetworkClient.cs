using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using VoxelEngine.Config;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Networking.Client;

/// <summary>Where a connection attempt currently is.</summary>
public enum NetworkStatus
{
    Connecting,
    Handshaken,
    Failed,
    Disconnected,
}

/// <summary>What the server's hello told the client: the world to generate and the starting pose.</summary>
public readonly record struct ServerHelloInfo(string WorldName, int Seed, double Time, Vector3 Spawn, int PlayerId);

/// <summary>
/// A client connection to a <c>GameServer</c>: the handshake (client hello out, server hello
/// in) and, after that, framed messages between a reader thread and the main thread. Inbound frames
/// land on <see cref="Inbound"/> and only the main thread drains it and touches the world; outbound
/// sends are lock-guarded. GL-free.
/// </summary>
public sealed class NetworkClient(ServerAddress address, string playerName, double timeoutSeconds, PlayerLook? look = null)
    : IDisposable
{
    private readonly object _writeGate = new();
    private readonly object _stateGate = new();
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private Stream? _testStream;
    private volatile bool _running;
    private Thread? _reader;

    internal NetworkClient(ServerAddress address, string playerName, double timeoutSeconds, Stream stream)
        : this(address, playerName, timeoutSeconds)
    {
        _testStream = stream;
        _status = NetworkStatus.Handshaken;
    }

    // Written by the connect and reader threads, read by the main thread every frame: published
    // through volatile fields (the hello info is boxed so the reference write is atomic). Error and
    // Server are always written before the Status that announces them.
    private volatile NetworkStatus _status = NetworkStatus.Connecting;
    private volatile string? _error;
    private volatile StrongBox<ServerHelloInfo>? _server;
    private volatile WireIds? _wire;

    // How many of the server's missing content names a refused connect lists before "and N more"
    private const int MissingNamesShown = 8;

    public ServerAddress Address { get; } = address;
    public string PlayerName { get; } = playerName;
    public NetworkStatus Status => _status;
    public string? Error => _error;
    public ServerHelloInfo? Server => _server?.Value;

    /// <summary>The server's id tables from its hello, set before <see cref="Server"/>: every reader and writer of this
    /// connection passes them, so ids cross the wire in the server's numbering. Null on a test stream, where ids pass
    /// through unchanged.</summary>
    public WireIds? Wire => _wire;

    /// <summary>Framed payloads (message id first) read by the reader thread for the main thread.</summary>
    public ConcurrentQueue<byte[]> Inbound { get; } = new();

    /// <summary>
    /// Runs the connect and handshake. Blocks, so call it on a background thread; on success
    /// <see cref="Status"/> is <see cref="NetworkStatus.Handshaken"/> and the reader thread is up.
    /// </summary>
    public void Connect()
    {
        try
        {
            var tcp = new TcpClient { NoDelay = true };
            // Owned from here on, so every failure path below (Fail) disposes it, the connect
            // timeout included: the pending ConnectAsync is abandoned with its socket closed.
            _tcp = tcp;
            if (!tcp.ConnectAsync(Address.Host, Address.Port).Wait(TimeSpan.FromSeconds(timeoutSeconds)))
            {
                Fail($"Timed out connecting to {Address}");
                return;
            }

            tcp.SendTimeout = NetworkConfig.NetSendTimeoutMs;
            _stream = tcp.GetStream();
            // Client sends run on the game thread, so use the same finite bound as server writes.
            _stream.WriteTimeout = NetworkConfig.NetSendTimeoutMs;
            // The handshake read is bounded: a server that accepts but never answers fails the
            // connect instead of leaving the connecting screen up forever.
            _stream.ReadTimeout = (int)Math.Min(int.MaxValue, timeoutSeconds * 1000.0);

            using (var hello = new PacketWriter(NetMessage.ClientHello))
            {
                hello.Write(NetFraming.ProtocolVersion);
                hello.Write(PlayerName);
                PlayerLookCodec.Write(hello, look ?? PlayerLook.Default);
                Send(hello.ToArray());
            }

            var payload = NetFraming.ReadFrame(_stream);
            if (payload == null)
            {
                Fail("Server closed the connection during handshake");
                return;
            }

            using var reader = new PacketReader(payload);
            if (reader.Message != NetMessage.ServerHello)
            {
                Fail($"Unexpected handshake reply {reader.Message}");
                return;
            }

            var version = reader.ReadInt();
            if (version != NetFraming.ProtocolVersion)
            {
                Fail($"Server protocol {version} does not match {NetFraming.ProtocolVersion}");
                return;
            }

            var playerId = reader.ReadInt();
            var worldName = reader.ReadString();
            var seed = reader.ReadInt();
            var time = reader.ReadDouble();
            var spawn = reader.ReadVector3();
            var wire = WireIds.Read(reader);
            if (wire.Missing.Count > 0)
            {
                Fail($"The server has content this game lacks: {string.Join(", ", wire.Missing.Take(MissingNamesShown))}" +
                     (wire.Missing.Count > MissingNamesShown ? $" and {wire.Missing.Count - MissingNamesShown} more" : ""));
                return;
            }
            _wire = wire;
            _server = new StrongBox<ServerHelloInfo>(new ServerHelloInfo(worldName, seed, time, spawn, playerId));

            // Play reads block for as long as the server is quiet; the idle sweep and KeepAlive
            // cover a dead peer from here on.
            _stream.ReadTimeout = Timeout.Infinite;
            _running = true;
            // Handshaken before the reader starts, so a server that closes at once cannot have
            // its Disconnected overwritten by a late Handshaken.
            _status = NetworkStatus.Handshaken;
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "net-client-read" };
            _reader.Start();
        }
        catch (System.IO.IOException e) when (e.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut })
        {
            Fail("Timed out waiting for the server's handshake");
        }
        catch (Exception e)
        {
            // Runs on a dedicated thread: any escape would tear the process down, so a refused,
            // unreachable or timed-out server is reported through Status instead.
            Fail(e is AggregateException ? e.InnerException?.Message ?? e.Message : e.Message);
        }
    }

    private void ReadLoop()
    {
        try
        {
            while (_running && _stream != null)
            {
                var payload = NetFraming.ReadFrame(_stream);
                if (payload == null)
                    break;
                Inbound.Enqueue(payload);
            }
        }
        catch (Exception e) when (e is System.IO.IOException or SocketException or ObjectDisposedException)
        {
        }

        // A concurrent failed send is terminal and must not be hidden by this reader's exit.
        lock (_stateGate)
        {
            if (_status == NetworkStatus.Handshaken)
                _status = NetworkStatus.Disconnected;
        }
    }

    public void Send(byte[] payload)
    {
        var stream = (Stream?)_testStream ?? _stream;
        if (stream == null)
            return;
        lock (_writeGate)
        {
            if (_status == NetworkStatus.Failed)
                return;
            try
            {
                NetFraming.WriteFrame(stream, payload);
            }
            catch (Exception e) when (e is System.IO.IOException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
                Fail($"Connection to {Address} failed while sending: {e.Message}");
            }
        }
    }

    private void Fail(string message)
    {
        lock (_stateGate)
        {
            if (_status == NetworkStatus.Failed)
                return;
            _error = message;
            _status = NetworkStatus.Failed;
        }
        try { _tcp?.Dispose(); } catch (SocketException) { }
        try { _stream?.Dispose(); } catch (IOException) { }
        try { _testStream?.Dispose(); } catch (IOException) { }
    }

    public void Dispose()
    {
        _running = false;
        try { _tcp?.Close(); } catch (SocketException) { }
        if (_tcp == null)
            try { _testStream?.Dispose(); } catch (IOException) { }
        var reader = _reader;
        if (reader != null && (reader.ThreadState & ThreadState.Unstarted) == 0)
            reader.Join(1000);
        _reader = null;
    }
}
