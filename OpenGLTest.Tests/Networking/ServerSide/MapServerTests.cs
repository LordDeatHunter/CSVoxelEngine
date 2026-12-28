using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Map items over a loopback server: a client's Use of a volcano or pyramid map is read on the server for that player, in
/// the background, which marks the nearest place and spends the map in the server's inventory; the client hears the read
/// start and end as toasts (<see cref="NetMessage.Toast"/>) and its inventory snapshot brings the mark and the spent map.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MapServerTests : IDisposable
{
    // A Dynamic seed whose nearest volcano to the spawn lies a short way out
    private const int Seed = 123456;

    private readonly World _world;
    private readonly GameServer _server;
    private readonly FlatWorldSource _source;
    private readonly List<string> _toasts = [];
    private PlayerSaveData.InventoryData? _inventory;

    public MapServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        // A flat plateau around the spawn, cheap to stream (a Dynamic world's own terrain is slow to generate cold),
        // covering no volcano the read may find
        _source = new FlatWorldSource(-40, 40, -40, 40, 64, ContentRegistry.RequireBlock("stone").Id, Biome.Forest,
            warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: _source);
        _server = new GameServer(_world, "Test World", Seed, 0);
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
        return client;
    }

    private void Tick(NetworkClient client)
    {
        _world.Update(0.02, null);
        _server.Pump(0.02);
        Thread.Sleep(2);
        while (client.Inbound.TryDequeue(out var payload))
        {
            using var reader = new PacketReader(payload);
            switch (reader.Message)
            {
                case NetMessage.Toast:
                    _toasts.Add(reader.ReadString());
                    break;
                case NetMessage.InventoryState:
                    reader.ReadInt();
                    _inventory = InventoryNetCodec.Decode(reader.ReadBytes());
                    break;
            }
        }
    }

    private void TickUntil(NetworkClient client, Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 30) Tick(client);
        Assert.True(done(), what);
    }

    [Theory]
    [InlineData("volcano_map", MapPlace.Volcano)]
    [InlineData("pyramid_map", MapPlace.Pyramid)]
    [InlineData("lost_garden_map", MapPlace.LostGarden)]
    [InlineData("den_map", MapPlace.Den)]
    public void AClientsReadMarksTheNearestPlaceAndSpendsTheMapOnTheServer(string mapName, MapPlace place)
    {
        var ana = Connect("Ana");
        Assert.True(_server.TryGetPlayer(ana.Server!.Value.PlayerId, out var player));
        var map = ContentRegistry.RequireItem(mapName).Id;
        Assert.True(player.Inventory.Add(map, 2));
        player.Inventory.Select(Enumerable.Range(0, Inventory.SlotCount).First(i => player.Inventory.IdAt(i) == map));
        var eye = player.Position;
        Assert.True(PlaceMarking.TryFindNearest(place, eye.X, eye.Z, (_, _) => false, _source, out var nearest));

        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, 1, WorldIntent.Use(eye, -Vector3.UnitZ, null));
            ana.Send(writer.ToArray());
        }
        TickUntil(ana, () => player.Inventory.MarksOf(place).Count == 1, "the server never marked the place");

        // The server's inventory: the nearest place marked, one map spent
        Assert.True(player.Inventory.MarksOf(place).Contains(nearest.X, nearest.Z));
        Assert.Equal(1, player.Inventory.CountFor(map));

        // The client's: its snapshot brings the mark and the spent map, and it heard the read start and end
        var mirror = Inventory.Empty();
        TickUntil(ana, () =>
        {
            if (_toasts.Count < 2 || _inventory == null) return false;
            mirror.Import(_inventory);
            return mirror.MarksOf(place).Count == 1;
        }, "the client never heard back");
        Assert.True(mirror.MarksOf(place).Contains(nearest.X, nearest.Z));
        Assert.Equal(1, mirror.CountFor(map));
        Assert.Equal(MapPlaces.Reading, _toasts[0]);
        Assert.Equal(MapPlaces.MarkedText(place, nearest.Distance), _toasts[^1]);
    }
}
