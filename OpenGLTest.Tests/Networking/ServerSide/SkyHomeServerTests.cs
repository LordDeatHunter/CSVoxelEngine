using System;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A sky home over a loopback server: the miller's windmill, which the world built and nobody ever touched, turns its
/// quern on the server, and a client that joins beside it is told so.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyHomeServerTests : IDisposable
{
    private const int Ground = 40;

    private readonly World _world;
    private readonly GameServer _server;

    public SkyHomeServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        using var layout = JsonDocument.Parse($$"""
            { "floor": { "top": {{Ground}}, "thickness": 8 },
              "structures": [ { "name": "sky_home_mill", "pos": [4, {{Ground + 1}}, 4], "turns": 1 } ] }
            """);
        var source = new TestWorldSource(TestWorldLayout.Parse(layout.RootElement));
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true,
            spawn: source.SpawnEye(Camera.EyeHeight), worldSource: source);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        _world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void AClientBesideAMillNobodyTouchedSeesItDriveItsQuern()
    {
        using var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), "Visitor", 5.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            var chunks = mirror.GetChunkManager();
            chunks.Headless = true;
            var streamer = new ClientChunkStreamer(chunks, (_, _, _) => { }, (_, _) => { });
            (int X, int Y, int Z)? quern = null;
            sw.Restart();
            while (sw.Elapsed.TotalSeconds < 30 && (quern is not { } at || mirror.Power.QuernSpeed(at) <= 0f))
            {
                _world.Update(0.05, null);
                _server.Pump(0.05);
                Thread.Sleep(2);
                while (client.Inbound.TryDequeue(out var payload)) Take(payload, mirror, streamer);
                mirror.Power.Update(0.05f, chunks, authoritative: false);
                if (quern != null) continue;
                quern = FindQuern();
                // The client asks for the cells round it
                if (quern is { } found)
                    for (var dx = -1; dx <= 1; dx++)
                    for (var dy = -1; dy <= 1; dy++)
                    for (var dz = -1; dz <= 1; dz++)
                        Request(client, (found.X >> Chunk.SizeShift) + dx, (found.Y >> Chunk.SizeShift) + dy, (found.Z >> Chunk.SizeShift) + dz);
            }

            Assert.NotNull(quern);
            Assert.True(_world.Power.QuernSpeed(quern.Value) > 0f, "the mill stands still on the server");
            Assert.True(mirror.Power.QuernSpeed(quern.Value) > 0f, "the mill stands still at the client");
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    private static void Take(byte[] payload, World mirror, ClientChunkStreamer streamer)
    {
        using var reader = new PacketReader(payload);
        // Message reads the id off the stream, so it is read once
        var message = reader.Message;
        if (message == NetMessage.StationState) mirror.ClientMirror.ApplyNetworkStations(reader);
        else if (message == NetMessage.ChunkData) streamer.ApplyChunk(reader.ReadInt(), reader.ReadInt(), reader.ReadInt(), reader.ReadBytes());
    }

    private static void Request(NetworkClient client, int cx, int cy, int cz)
    {
        using var writer = new PacketWriter(NetMessage.ChunkRequest);
        writer.Write(cx);
        writer.Write(cy);
        writer.Write(cz);
        client.Send(writer.ToArray());
    }

    private (int X, int Y, int Z)? FindQuern()
    {
        var id = ContentRegistry.RequireBlock("quern").Id;
        for (var x = 4; x < 21; x++)
        for (var z = 4; z < 21; z++)
        for (var y = Ground; y < Ground + 16; y++)
            if (_world.GetChunkManager().GetBlockGlobal(x, y, z) == id) return (x, y, z);
        return null;
    }
}
