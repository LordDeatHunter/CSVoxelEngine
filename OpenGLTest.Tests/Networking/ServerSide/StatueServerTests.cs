using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Garden statues over a loopback server: a gift a client lays into a statue's hands reaches every player and whoever joins
/// later and leaves the giver's inventory, and only the server gives it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StatueServerTests : IDisposable
{
    private const int FloorY = 10;
    private const int Reach = 32;

    private static readonly (int X, int Y, int Z) Cell = (0, FloorY + 1, 0);
    private static readonly Vector3 Beside = new(0.5f, FloorY + 1 + Camera.EyeHeight + 0.02f, 2.5f);

    private readonly World _world;
    private readonly GameServer _server;
    // The changed statues each client was last sent
    private readonly Dictionary<NetworkClient, StatueChange[]> _seen = new(ReferenceEqualityComparer.Instance);

    public StatueServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var source = new FlatWorldSource(-Reach, Reach, -Reach, Reach, FloorY, ContentRegistry.RequireBlock("stone").Id,
            Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, spawn: Beside,
            worldSource: source);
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
        _seen[client] = [];
        return client;
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 30)
        {
            _world.Update(0.02, null);
            _server.Pump(0.02);
            Thread.Sleep(2);
            foreach (var client in _seen.Keys.ToArray())
                while (client.Inbound.TryDequeue(out var payload))
                {
                    using var reader = new PacketReader(payload);
                    if (reader.Message == NetMessage.GardenStatues) _seen[client] = StatueNetCodec.Read(reader);
                }
        }
        Assert.True(done(), what);
    }

    private GardenStatue StandStatue()
    {
        var chunks = _world.GetChunkManager();
        TickUntil(() => chunks.TryGetCell(Cell.X, Cell.Y, Cell.Z, out _, out _), "the statue's chunk never loaded");
        var (lx, ly, lz) = VoxelCoords.LocalOf(Cell.X, Cell.Y, Cell.Z);
        var chunk = chunks.ChunkAt(Cell.X, Cell.Y, Cell.Z)!;
        chunk.SetBlockRaw(lx, ly, lz, GardenPalette.StatueOf(StatueSign.Moon), 0);
        chunk.SetBlockRaw(lx, ly + 1, lz, GardenPalette.StatueUpper, 0);
        return _world.Statues.StandLoose(new GardenStatueSpot(Cell.X, Cell.Z, Cell.Y, 0f, Holds: true, Sign: StatueSign.Moon));
    }

    private bool Sees(NetworkClient client, ushort held) => _seen[client].Any(change => change.Cell == Cell && change.HeldId == held);

    [Fact]
    public void AGiftOnePlayerGivesReachesTheOthersAndWhoeverJoinsLater()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        var statue = StandStatue();
        TickUntil(() => _world.IsPlaying, "the world never started to play");
        Assert.True(_server.TryGetPlayer(alice.Server!.Value.PlayerId, out var player));
        var apple = ContentRegistry.RequireItem("apple").Id;
        player.Inventory.Add(apple);
        Assert.True(player.Inventory.PickBlock(apple));

        var intent = new WorldIntent(NetIntentKind.Use, player.Position, Vector3.Normalize(statue.Middle - player.Position));
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, 1, intent);
            alice.Send(writer.ToArray());
        }
        TickUntil(() => Sees(alice, apple) && Sees(bob, apple), "the gift never reached both players");
        Assert.Equal(apple, statue.HeldId);
        Assert.Equal(0, player.Inventory.SelectedCount);

        var carol = Connect("Carol");
        TickUntil(() => Sees(carol, apple), "a player who joined later never saw the gift");
    }
}
