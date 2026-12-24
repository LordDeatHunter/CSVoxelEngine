using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Charcoal;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The black powder chain over a loopback server: a log pile lit on the server smolders in a client's mirror (what its
/// look-at label and smoke read) and is gone from it once it fell in to charred logs, and a stamp mill holding a powder
/// mix shows every part of it in the mirror.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CharcoalServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly int _top;
    private byte[]? _stations;

    public CharcoalServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        _top = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, _top,
            ContentRegistry.RequireBlock("stone").Id, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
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

    // One server step; the client's newest station snapshot is kept
    private void Tick(double dt, NetworkClient client)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        while (client.Inbound.TryDequeue(out var payload))
        {
            using var reader = new PacketReader(payload);
            if (reader.Message == NetMessage.StationState) _stations = payload;
        }
    }

    // Ticks until the condition holds of a client mirror of the newest station snapshot, or the time runs out
    private bool AwaitMirror(NetworkClient client, Func<World, bool> holds, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            Tick(0.1, client);
            if (_stations == null) continue;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(_stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                if (holds(mirror)) return true;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        return false;
    }

    private void SetCell(int x, int y, int z, ushort id, byte state = 0)
    {
        var chunk = _world.GetChunkManager().ChunkAt(x, y, z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        chunk.SetBlockRaw(lx, ly, lz, id, state);
    }

    // Ticks until the spawn's ground is loaded; returns the spawn column
    private (int X, int Z) AwaitGround(NetworkClient client)
    {
        var spawn = client.Server!.Value.Spawn;
        var (x, z) = ((int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        var manager = _world.GetChunkManager();
        var sw = Stopwatch.StartNew();
        while (manager.ChunkAt(x + 6, _top, z + 6) == null && sw.Elapsed.TotalSeconds < 30) Tick(0.05, client);
        Assert.NotNull(manager.ChunkAt(x + 6, _top, z + 6));
        return (x, z);
    }

    [Fact]
    public void AClientSeesALitPileSmolderAndThenFallInToCharcoal()
    {
        using var client = Connect("Collier");
        var (x, z) = AwaitGround(client);
        // A 2x1x2 stack of logs four cells off the spawn, buried in dirt but for the face it is lit through
        var (px, py, pz) = (x + 4, _top + 1, z + 4);
        var logs = (from dx in new[] { 0, 1 } from dz in new[] { 0, 1 } select (px + dx, py, pz + dz)).ToArray();
        for (var dx = -1; dx <= 2; dx++)
        for (var dz = -1; dz <= 2; dz++)
            SetCell(px + dx, py + 1, pz + dz, Block("dirt"));
        for (var dx = -1; dx <= 2; dx++)
        for (var dz = -1; dz <= 2; dz++)
            if (logs.Contains((px + dx, py, pz + dz))) SetCell(px + dx, py, pz + dz, Block("oak_log"), WoodState.Detached);
            else SetCell(px + dx, py, pz + dz, Block("dirt"));
        SetCell(px - 1, py, pz, 0);
        var lit = logs[0];
        Assert.True(_world.CharcoalPiles.Ignite(_world.GetChunkManager(), lit));
        SetCell(px - 1, py, pz, Block("dirt"));

        Assert.True(AwaitMirror(client, m => m.CharcoalPiles.PileOf(lit) is
            { Phase: CharcoalPilePhase.Smoldering } pile && pile.Logs.Count == logs.Length),
            "the client never saw the pile smolder");

        // Charred all but the last moment on the server: it falls in, and the client's mirror forgets it
        var server = _world.CharcoalPiles.PileOf(lit)!;
        server.Progress = server.TotalSeconds - 0.01f;
        Assert.True(AwaitMirror(client, m => m.CharcoalPiles.Piles.Count == 0), "the client never saw the pile end");
        Assert.All(logs, c => Assert.Equal(Block("charcoal_heap"), _world.GetChunkManager().GetBlockGlobal(c.Item1, c.Item2, c.Item3)));
    }

    [Fact]
    public void AClientSeesEveryPartOfTheMixAStampMillHolds()
    {
        using var client = Connect("Miller");
        var (x, z) = AwaitGround(client);
        var cell = (x + 3, _top + 1, z + 3);
        // The whole 2x2x2 structure, as a player's frames convert into it
        Multiblock.Convert(_world.GetChunkManager(), new Vector3(cell.Item1, cell.Item2, cell.Item3), 0,
            ContentRegistry.RequireBlock("stamp_mill"), []);
        var mix = ContentRegistry.CrushRecipes.Select(MachineRecipe.From).First(r => r.Mix != null);
        foreach (var (id, count) in mix.Mix!.Take(2))
            Assert.Equal(count, _world.Machines.TryInsert(cell, MachineKind.Crush, id, count));

        Assert.True(AwaitMirror(client, m => m.Machines.StateAt(cell) is { } held
                && mix.Mix!.Take(2).All(p => held.CountOf(p.Id) == p.Count)),
            "the client never saw the mill's mix");
    }
}
