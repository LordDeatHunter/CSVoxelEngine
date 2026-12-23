using System;
using System.Diagnostics;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

/// <summary>
/// A client joining a real <see cref="GameServer"/> over loopback stays behind its loading screen
/// (<see cref="ClientJoinGate"/>) until the terrain around it has streamed in and meshed, exactly as a singleplayer
/// world loads, and gets its look back the moment the gate opens: the loading screen's tiles vanish over a world that
/// is there, on a client as in singleplayer.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ClientJoinGateTests : IDisposable
{
    private const double Dt = 1.0 / 30.0;

    private readonly World _server;
    private readonly GameServer _host;
    private World? _client;
    private NetworkClient? _connection;
    private ClientChunkStreamer? _streamer;

    public ClientJoinGateTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _server = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true);
        _host = new GameServer(_server, "Test World", WorldSeed.Default, 0);
        _host.Start();
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _host.Dispose();
        _client?.SaveAndDispose();
        _server.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void AJoinedClientIsHeldUntilItsTerrainStreamedInThenGetsItsLookBack()
    {
        Connect();
        var client = _client!;
        var gate = new ClientJoinGate(client);

        // Nothing has arrived: the screen stays up and the look is held, as while a singleplayer world loads
        Assert.False(gate.Update(client, 0.0));
        Assert.False(gate.IsOpen);
        Assert.True(client.Camera.SuppressLook);

        // The gate's own clock stands still here, so only the terrain can open it; a fresh server under a busy test
        // machine may need a while to generate what the client asks for
        var progress = gate.Progress;
        var clock = Stopwatch.StartNew();
        while (!gate.IsOpen && clock.Elapsed.TotalSeconds < 240)
        {
            Frame();
            gate.Update(client, 0.0);
            Assert.True(gate.Progress >= progress);
            progress = gate.Progress;
            // Held for as long as the gate is closed
            Assert.Equal(!gate.IsOpen, client.Camera.SuppressLook);
        }

        // Opened by the terrain being there
        Assert.True(gate.IsOpen);
        var (ready, total) = WorldLoadGate.Count(client.GetChunkManager(), client.Camera.Position,
            StreamingConfig.LoadReadyRadiusChunks);
        Assert.Equal(total, ready);
        Assert.False(client.Camera.SuppressLook);

        // And it stays open, whatever the player does with the look afterwards
        client.Camera.SuppressLook = true;
        Assert.True(gate.Update(client, Dt));
        Assert.True(client.Camera.SuppressLook);
    }

    private void Connect()
    {
        _connection = new NetworkClient(new ServerAddress("127.0.0.1", _host.BoundPort), "Client", 5.0);
        new Thread(_connection.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (_connection.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _host.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, _connection.Status);

        _client = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true,
            spawn: _connection.Server!.Value.Spawn);
        _client.GetChunkManager().Headless = true;
        _streamer = new ClientChunkStreamer(_client.GetChunkManager(),
            (cx, cy, cz) => Send(NetMessage.ChunkRequest, w => { w.Write(cx); w.Write(cy); w.Write(cz); }),
            (cx, cz) => Send(NetMessage.ColumnRequest, w => { w.Write(cx); w.Write(cz); }));
    }

    private void Send(NetMessage message, Action<PacketWriter> body)
    {
        using var writer = new PacketWriter(message);
        body(writer);
        _connection!.Send(writer.ToArray());
    }

    // One frame of both sides, the server first: it answers the chunk and column requests the client's streamer sent
    private void Frame()
    {
        _server.Update(Dt, null);
        _host.Pump(Dt);
        Thread.Sleep(1);
        while (_connection!.Inbound.TryDequeue(out var payload))
        {
            using var reader = new PacketReader(payload);
            switch (reader.Message)
            {
                case NetMessage.ChunkData:
                {
                    var cx = reader.ReadInt();
                    var cy = reader.ReadInt();
                    var cz = reader.ReadInt();
                    _streamer!.ApplyChunk(cx, cy, cz, reader.ReadBytes());
                    break;
                }
                case NetMessage.ColumnTerrain:
                {
                    var cx = reader.ReadInt();
                    var cz = reader.ReadInt();
                    _streamer!.ApplyColumn(cx, cz, reader.ReadBytes());
                    break;
                }
            }
        }
        _streamer!.Update(_client!.Camera.Position, Dt);
        _client.Update(Dt, null);
    }
}
