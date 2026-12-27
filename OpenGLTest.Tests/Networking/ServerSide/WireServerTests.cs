using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Electricity;
using VoxelEngine.Electricity.Net;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>Electric wires over a loopback server: one client hangs a wire and pays for it, every client is sent it as the
/// server has it, a client without wire hangs none, and once cut it is gone everywhere.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WireServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, WireGraph> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly int _y;
    private int _seq = 100;

    public WireServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var floorY = (int)MathF.Floor(SpawnOverrides.SpawnPosition().Y - Camera.EyeHeight) - 1;
        _y = floorY + 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, floorY,
            ContentRegistry.RequireBlock("stone").Id, Biome.Desert, warmth: 0.9f, wetness: 0.1f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: source);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        _world.SaveAndDispose();
    }

    private (NetworkClient Client, ServerPlayer Player) Connect(string name)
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
        _seen[client] = new WireGraph();
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return (client, player);
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 15) Tick();
        Assert.True(done(), what);
    }

    private void Tick()
    {
        _world.Update(0.02, null);
        _server.Pump(0.02);
        Thread.Sleep(2);
        foreach (var (client, graph) in _seen)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                if (reader.Message == NetMessage.Wires) WireNetCodec.Apply(reader, graph);
            }
    }

    private void Send(NetworkClient client, WorldIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_seq, intent);
        client.Send(writer.ToArray());
    }

    [Fact]
    public void AWireOneClientHangsAndCutsIsSeenByAll()
    {
        var (ana, anaPlayer) = Connect("Ana");
        var (bo, boPlayer) = Connect("Bo");
        using var first = ana;
        using var second = bo;
        var chunks = _world.GetChunkManager();
        var (x, z) = ((int)MathF.Floor(anaPlayer.Position.X), (int)MathF.Floor(anaPlayer.Position.Z));
        TickUntil(() => chunks.ChunkAt(x - 3, _y, z) != null && chunks.ChunkAt(x + 3, _y, z) != null
                        && chunks.ChunkAt(x - 3, _y - 1, z) != null && chunks.ChunkAt(x + 3, _y - 1, z) != null, "the ground never loaded");
        var (a, b) = ((x - 3, _y + 1, z + 2), (x + 3, _y + 1, z + 2));
        var connector = ContentRegistry.RequireBlock("wire_connector").Id;
        foreach (var (cx, cy, cz) in new[] { a, b })
            chunks.ChunkAt(cx, cy, cz)!.PlaceBlockAt(new Vector3(cx, cy, cz), connector, chunks, FaceMount.Up);

        var wire = ContentRegistry.RequireItem("copper_wire").Id;
        anaPlayer.Inventory.Add(wire, 10);
        anaPlayer.Inventory.PickBlock(wire);
        var eye = anaPlayer.Position;
        var graph = _world.Electricity.Graph;

        // Bo holds none, so his asking hangs nothing
        boPlayer.Position = eye;
        Send(bo, WorldIntent.WireHang(eye, Vector3.UnitZ, a, b, wire));
        for (var i = 0; i < 20; i++) Tick();
        Assert.Empty(graph.Spans);

        Send(ana, WorldIntent.WireHang(eye, Vector3.UnitZ, a, b, wire));
        TickUntil(() => graph.Spans.Count == 1, "the server never hung the wire");
        var span = graph.Spans.Values.Single();
        Assert.Equal(10 - span.Items, anaPlayer.Inventory.CountFor(wire));
        TickUntil(() => _seen.Values.All(g => g.Span(span.Id) is { } seen && seen.ItemId == wire
                                              && Vector3.Distance(seen.Curve.PointAt(0.5f), span.Curve.PointAt(0.5f)) < 1e-3f),
            "a client never got the wire");

        var cutter = ContentRegistry.RequireItem("wirecutter").Id;
        anaPlayer.Inventory.Add(cutter);
        anaPlayer.Inventory.PickBlock(cutter);
        Send(ana, WorldIntent.WireCut(eye, Vector3.UnitZ, span.Id));
        TickUntil(() => graph.Spans.Count == 0 && _seen.Values.All(g => g.Spans.Count == 0), "the wire never went everywhere");
        Assert.Equal(10, anaPlayer.Inventory.CountFor(wire));
    }
}
