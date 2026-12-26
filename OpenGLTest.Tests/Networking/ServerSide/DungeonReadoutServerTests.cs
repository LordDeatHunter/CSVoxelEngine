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
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The dungeon strip over a loopback server: every player inside a tower, whoever joins later too, is told its
/// floor and its skeletons, and told again when they fell, and nothing is sent while nothing changes.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DungeonReadoutServerTests : IDisposable
{
    private const int FloorY = 10;
    private const int Reach = 32;

    private readonly World _world;
    private readonly GameServer _server;
    // Every readout each client was sent
    private readonly Dictionary<NetworkClient, List<DungeonReadout?>> _told = new(ReferenceEqualityComparer.Instance);

    public DungeonReadoutServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var source = new FlatWorldSource(-Reach, Reach, -Reach, Reach, FloorY, ContentRegistry.RequireBlock("stone").Id,
            Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true,
            spawn: new Vector3(0.5f, FloorY + 1 + Camera.EyeHeight + 0.02f, 0.5f), worldSource: source);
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
        _told[client] = [];
        return client;
    }

    private void Tick()
    {
        _world.Update(0.02, null);
        _server.Pump(0.02);
        Thread.Sleep(2);
        foreach (var (client, told) in _told)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                if (reader.Message == NetMessage.DungeonReadout) told.Add(DungeonReadoutCodec.Read(reader));
            }
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 30) Tick();
        Assert.True(done(), what);
    }

    [Fact]
    public void EveryPlayerInATowerIsToldOfItsFloorAndOfEveryChange()
    {
        // The ground floor holds the player, its piles far enough up the far side not to matter
        _world.Towers.Track(TowerRecord.Build((900, 900), 0, 0, 14,
        [
            (FloorY, FloorY + 6, (IReadOnlyList<(int X, int Y, int Z)>)[(6, FloorY + 1, 6)], (IReadOnlyList<(int X, int Y, int Z)>)[]),
            (FloorY + 6, FloorY + 12, (IReadOnlyList<(int X, int Y, int Z)>)[(6, FloorY + 7, 6)], (IReadOnlyList<(int X, int Y, int Z)>)[]),
        ], hasSite: false));
        using var first = Connect("Climber");
        TickUntil(() => _told[first].Count > 0, "the player was never told of the tower");
        var before = Assert.NotNull(_told[first][^1]);
        Assert.Equal(DungeonThemeKeys.Tower, before.Theme);
        Assert.Equal(DungeonPiece.Skeleton, before.Main.Piece);
        Assert.True(before.Main is { Done: 0, Total: > 0 });

        // No second message while nothing changes
        var count = _told[first].Count;
        for (var i = 0; i < 40; i++) Tick();
        Assert.Equal(count, _told[first].Count);

        using var second = Connect("Follower");
        TickUntil(() => _told[second].LastOrDefault() == before, "whoever joined later was never told");

        Assert.True(_world.ClearTowerFloor(new Vector3(0.5f, FloorY + 1f, 0.5f), 0));
        TickUntil(() => _told.Values.All(told => told[^1] is { Main.IsCleared: true, Door: DungeonDoor.Open }),
            "the cleared floor never reached both players");
    }
}
