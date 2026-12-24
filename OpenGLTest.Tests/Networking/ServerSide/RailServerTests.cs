using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Railway.Net;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The railway over a loopback server: track is laid by a client's two clicks as the server judges them (paid in rails,
/// refused without), and every client is sent the span; two players ride two carts at once, a rider's keys move only
/// its own cart, every client hears where both carts are and who rides them, and a dismount frees the seat.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RailServerTests : IDisposable
{
    private sealed class Inbox
    {
        public readonly TrackGraph Track = new();
        public List<CartSnapshot> Carts = [];
    }

    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, Inbox> _inboxes = new(ReferenceEqualityComparer.Instance);
    private readonly float _groundY;

    public RailServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        var floorY = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        _groundY = floorY + 1;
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
        _inboxes[client] = new Inbox();
        return client;
    }

    private ServerPlayer PlayerOf(NetworkClient client)
    {
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return player;
    }

    private void Tick(double dt)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        foreach (var (client, inbox) in _inboxes)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                switch (reader.Message)
                {
                    case NetMessage.RailTrack:
                        RailNetCodec.Apply(reader, inbox.Track);
                        break;
                    case NetMessage.RailCarts:
                        var carts = new List<CartSnapshot>();
                        RailNetCodec.ReadCarts(reader, carts);
                        inbox.Carts = carts;
                        break;
                }
            }
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 15) Tick(0.02);
        Assert.True(done(), what);
    }

    private void TickFor(int ticks)
    {
        for (var i = 0; i < ticks; i++) Tick(0.02);
    }

    private static int _seq = 100;

    private static void Intent(NetworkClient client, WorldIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_seq, intent);
        client.Send(writer.ToArray());
    }

    // The player stood at eye, clicking toward a point
    private static void ClickAt(NetworkClient client, ServerPlayer player, Vector3 eye, Vector3 at)
    {
        player.Position = eye;
        Intent(client, WorldIntent.Use(eye, Vector3.Normalize(at - eye), null));
    }

    private void WaitForGround(Vector3 point)
    {
        var chunks = _world.GetChunkManager();
        TickUntil(() => chunks.ChunkAt((int)MathF.Floor(point.X), (int)point.Y - 1, (int)MathF.Floor(point.Z)) != null
                        && chunks.ChunkAt((int)MathF.Floor(point.X) + 16, (int)point.Y - 1, (int)MathF.Floor(point.Z)) != null,
            "the ground never loaded");
    }

    [Fact]
    public void TrackIsLaidAsTheServerJudgesTheClicksAndEveryClientGetsIt()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var rail = ContentRegistry.RequireItem("rail").Id;
        anaPlayer.Inventory.Add(rail, 20);
        anaPlayer.Inventory.PickBlock(rail);
        var origin = new Vector3(MathF.Floor(anaPlayer.Position.X) + 0.3f, _groundY, MathF.Floor(anaPlayer.Position.Z) + 0.3f);
        WaitForGround(origin);
        var eye = origin + new Vector3(0f, Camera.EyeHeight, 0f);
        var graph = _world.Railway.Graph;

        // Ana's first click sets the start, her second lays the span and pays for it
        ClickAt(ana, anaPlayer, eye, origin + new Vector3(2f, 0f, 0f));
        TickFor(5);
        Assert.Empty(graph.Spans);
        ClickAt(ana, anaPlayer, eye, origin + new Vector3(8f, 0f, 0f));
        TickUntil(() => graph.Spans.Count == 1, "Ana's second click never laid the span");
        var span = graph.Spans.Values.Single();
        Assert.Equal(20 - span.Rails, anaPlayer.Inventory.CountFor(rail));

        // Both clients are sent it, curve and all
        foreach (var client in new[] { ana, bo })
            TickUntil(() => _inboxes[client].Track.Span(span.Id) is { } mirrored
                            && Vector3.Distance(mirrored.Curve.End, span.Curve.End) < 1e-3f
                            && Vector3.Distance(mirrored.Curve.PointAt(span.Length / 2), span.Curve.PointAt(span.Length / 2)) < 1e-3f,
                "a client never got the span");

        // Bo holds no rails: his clicks lay nothing
        boPlayer.Inventory.PickBlock(rail);
        var boEye = eye + new Vector3(0f, 0f, 3f);
        ClickAt(bo, boPlayer, boEye, origin + new Vector3(2f, 0f, 3f));
        TickFor(5);
        ClickAt(bo, boPlayer, boEye, origin + new Vector3(8f, 0f, 3f));
        TickFor(20);
        Assert.Single(graph.Spans);

        // Ana's strike takes it up again and gives the rails back; the clients hear it go
        Intent(ana, WorldIntent.RailStrike(eye, Vector3.UnitX, span.Id, span: true));
        TickUntil(() => graph.Spans.Count == 0, "the strike never broke the span");
        Assert.Equal(20, anaPlayer.Inventory.CountFor(rail));
        foreach (var client in new[] { ana, bo })
            TickUntil(() => _inboxes[client].Track.Span(span.Id) == null, "a client never heard the span go");
    }

    [Fact]
    public void TwoPlayersRideTwoCartsAndEveryClientSeesBoth()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var origin = new Vector3(MathF.Floor(anaPlayer.Position.X) + 0.5f, _groundY, MathF.Floor(anaPlayer.Position.Z) + 0.5f);
        WaitForGround(origin);
        var graph = _world.Railway.Graph;
        var a = graph.AddNode(origin, 0f, 0f);
        var b = graph.AddNode(origin + new Vector3(30f, 0f, 0f), 0f, 0f);
        var line = graph.AddSpan(a, 1, b, -1, TrackLook.New, 15);
        var first = _world.Railway.Carts.Add(CartKind.Plain, graph, line, 4f)!;
        var second = _world.Railway.Carts.Add(CartKind.Plain, graph, line, 20f)!;

        // Each clicks the cart beside it and sits in it
        var lift = new Vector3(0f, Camera.EyeHeight, 0f);
        ClickAt(ana, anaPlayer, first.Position + new Vector3(0f, 0f, 2f) + lift, first.Position + new Vector3(0f, 0.4f, 0f));
        ClickAt(bo, boPlayer, second.Position + new Vector3(0f, 0f, 2f) + lift, second.Position + new Vector3(0f, 0.4f, 0f));
        TickUntil(() => first.Rider == anaPlayer.Id && second.Rider == boPlayer.Id, "the clicks never seated both riders");
        Assert.True(anaPlayer.Riding && boPlayer.Riding);

        // Ana's keys push her cart alone; each rider is held on its own seat
        var start = (first.Distance, second.Distance);
        Intent(ana, WorldIntent.RailSteer(anaPlayer.Position, Vector3.UnitX, new CartInput(1, 0).Pack()));
        TickFor(60);
        Assert.True(first.Distance > start.Item1 + 0.5f, "Ana's push never moved her cart");
        Assert.Equal(start.Item2, second.Distance, 3);
        Assert.True(Vector3.Distance(anaPlayer.Position, RailwaySystem.SeatEye(first, 1f)) < 0.5f);

        // Every client hears both carts and who rides them
        foreach (var client in new[] { ana, bo })
            TickUntil(() => _inboxes[client].Carts.Any(c => c.Id == first.Id && c.Rider == anaPlayer.Id)
                            && _inboxes[client].Carts.Any(c => c.Id == second.Id && c.Rider == boPlayer.Id),
                "a client never saw both riders in their carts");

        // Getting out frees the seat
        Intent(ana, WorldIntent.Dismount(anaPlayer.Position, Vector3.UnitX));
        TickUntil(() => first.Rider == 0, "the dismount never freed the seat");
        Assert.False(anaPlayer.Riding);
        Assert.True(boPlayer.Riding);
    }
}
