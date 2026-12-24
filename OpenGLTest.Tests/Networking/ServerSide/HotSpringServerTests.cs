using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A hot spring over a loopback server, on a frozen plateau: a remote player soaking in water over sulfur warms on the
/// server (its cold gauge drains with no worn warmth) and its client sees the gauge fall, and the chunk the client
/// streams holds the same sulfur and water, hot on the client exactly where it is on the server (so the client meshes
/// the same steam vents).
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HotSpringServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly int _top;
    private int _clientCold = -1;

    public HotSpringServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        _top = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, _top,
            ContentRegistry.RequireBlock("stone").Id, Biome.Frozen, warmth: 0.95f, wetness: 0.05f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: source);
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

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    private NetworkClient Connect(string name)
    {
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 5.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        return client;
    }

    // One server step; the client's newest status and any streamed chunk are taken from its inbox
    private void Tick(double dt, NetworkClient client, ClientChunkStreamer? streamer = null)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        while (client.Inbound.TryDequeue(out var payload))
        {
            using var reader = new PacketReader(payload);
            // Message reads the id off the stream, so it is read once
            var message = reader.Message;
            if (message == NetMessage.PlayerStatus)
                _clientCold = PlayerStatusCodec.Read(reader).Cold;
            else if (message == NetMessage.ChunkData && streamer != null)
                streamer.ApplyChunk(reader.ReadInt(), reader.ReadInt(), reader.ReadInt(), reader.ReadBytes());
            else if (message == NetMessage.ColumnTerrain && streamer != null)
                streamer.ApplyColumn(reader.ReadInt(), reader.ReadInt(), reader.ReadBytes());
        }
    }

    private void SetCell(int x, int y, int z, ushort id, byte state = 0)
    {
        var chunk = _world.GetChunkManager().ChunkAt(x, y, z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        chunk.SetBlockRaw(lx, ly, lz, id, state);
    }

    [Fact]
    public void ARemotePlayerInASpringWarmsAndItsClientSeesTheGaugeFallAndTheSameHotWater()
    {
        using var client = Connect("Bather");
        // The client's own copy of the cells, fed from everything the server streams it
        var mirror = new ChunkManager(null!);
        var streamer = new ClientChunkStreamer(mirror, (_, _, _) => { }, (_, _) => { });
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        player.Creative = false;
        player.Flying = false;
        var spawn = client.Server.Value.Spawn;
        var (x, z) = ((int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        var manager = _world.GetChunkManager();
        var sw = Stopwatch.StartNew();
        while (manager.ChunkAt(x, _top, z) == null && sw.Elapsed.TotalSeconds < 30) Tick(0.05, client, streamer);
        Assert.NotNull(manager.ChunkAt(x, _top, z));

        // A pool dug into the plateau: sulfur at its bottom, water to the bather's chest
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            SetCell(x + dx, _top - 1, z + dz, Block("sulfur_block"));
            SetCell(x + dx, _top, z + dz, Block("water"), FluidState.Source);
            SetCell(x + dx, _top + 1, z + dz, Block("water"), FluidState.Source);
        }
        Assert.True(manager.IsHotWater(x, _top + 1, z));

        // Frozen through, then into the spring: the server drains the gauge and the client sees it fall
        player.Status.Exposure.Set(0f, 1f);
        player.Teleport(new Vector3(x + 0.5f, _top + Camera.EyeHeight, z + 0.5f));
        var full = -1;
        sw.Restart();
        while ((full < 0 || _clientCold >= full) && sw.Elapsed.TotalSeconds < 20)
        {
            Tick(0.1, client, streamer);
            if (full < 0 && _clientCold > 0) full = _clientCold;
        }
        Assert.True(full > 0, "the client never saw the frozen gauge");
        Assert.True(_clientCold < full, $"the client's gauge never fell in the spring (still {_clientCold})");
        Assert.True(player.Status.Exposure.Cold < 1f);

        // The client streams the spring's chunk: the same cells, hot where the server's are
        var (cx, cy, cz) = (x >> Chunk.SizeShift, (_top - 1) >> Chunk.SizeShift, z >> Chunk.SizeShift);
        using (var request = new PacketWriter(NetMessage.ChunkRequest))
        {
            request.Write(cx);
            request.Write(cy);
            request.Write(cz);
            client.Send(request.ToArray());
        }
        using (var request = new PacketWriter(NetMessage.ColumnRequest))
        {
            request.Write(cx);
            request.Write(cz);
            client.Send(request.ToArray());
        }
        sw.Restart();
        while (mirror.ChunkAt(x, _top - 1, z) == null && sw.Elapsed.TotalSeconds < 10) Tick(0.05, client, streamer);
        Assert.NotNull(mirror.ChunkAt(x, _top - 1, z));
        for (var y = _top - 1; y <= _top + 1; y++)
        {
            if ((y >> Chunk.SizeShift) != cy) continue;
            Assert.Equal(manager.GetBlockGlobal(x, y, z), mirror.GetBlockGlobal(x, y, z));
            Assert.Equal(manager.IsHotWater(x, y, z), mirror.IsHotWater(x, y, z));
        }
        Assert.True(mirror.IsHotWater(x, _top, z) || (_top >> Chunk.SizeShift) != cy);
    }
}
