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
using VoxelEngine.Simulation.Chests;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The railway over a loopback server: track is laid by a client's two clicks as the server judges them (paid in rails,
/// refused without), and every client is sent the span; two players ride two carts at once, a rider's keys move only
/// its own cart, every client hears where both carts are and who rides them, and a dismount frees the seat. A chest cart
/// opens in the chest screen for several players at once, refuses one out of reach, and spills its load once when broken.
/// Worldgen's track and the cart left on it are laid by the server alone and reach every client.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RailServerTests : IDisposable
{
    private sealed class Inbox
    {
        public readonly TrackGraph Track = new();
        public List<CartSnapshot> Carts = [];
        public ChestTarget? Chest;
        public ChestState? Contents;
        public bool Answered;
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
                    case NetMessage.ChestContents:
                        var answer = ChestNetCodec.ReadContents(reader);
                        inbox.Chest = answer?.Target;
                        inbox.Contents = answer?.Contents;
                        inbox.Answered = true;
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

    private static void Send(NetworkClient client, NetMessage message, Action<PacketWriter> body)
    {
        using var writer = new PacketWriter(message);
        body(writer);
        client.Send(writer.ToArray());
    }

    // Asks for the cart's chest standing at eye and waits for the server's answer
    private void OpenCart(NetworkClient client, ServerPlayer player, Vector3 eye, int cartId)
    {
        var inbox = _inboxes[client];
        player.Position = eye;
        inbox.Answered = false;
        Send(client, NetMessage.ChestOpen, w => ChestNetCodec.WriteOpen(w, ChestTarget.OfCart(cartId)));
        TickUntil(() => inbox.Answered, "the open was never answered");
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

        // Ana's blows with the rails in hand do nothing to it, however many
        for (var i = 0; i < 10; i++)
        {
            Intent(ana, WorldIntent.TrackStrike(eye, Vector3.UnitX, span.Id, 0f));
            TickFor(20);
        }
        Assert.Same(span, graph.Span(span.Id));

        // A pickaxe's first blow only counts; blow by blow it takes up the end aimed at and gives those rails back, while
        // the rest of the span stays, on the server and on every client
        var pickaxe = ContentRegistry.RequireItem("primitive_pickaxe").Id;
        anaPlayer.Inventory.Add(pickaxe);
        anaPlayer.Inventory.PickBlock(pickaxe);
        Intent(ana, WorldIntent.TrackStrike(eye, Vector3.UnitX, span.Id, 0f));
        TickFor(20);
        Assert.NotNull(graph.Span(span.Id));
        for (var i = 0; i < 40 && graph.Span(span.Id) != null; i++)
        {
            Intent(ana, WorldIntent.TrackStrike(eye, Vector3.UnitX, span.Id, 0f));
            TickFor(20);
        }
        var stub = Assert.Single(graph.Spans.Values);
        Assert.NotEqual(span.Id, stub.Id);
        Assert.True(stub.Length > span.Length / 2f, "the blow took up most of the span");
        Assert.Equal(20, anaPlayer.Inventory.CountFor(rail) + stub.Rails);
        foreach (var client in new[] { ana, bo })
            TickUntil(() => _inboxes[client].Track.Span(span.Id) == null
                            && _inboxes[client].Track.Span(stub.Id) is { } mirrored
                            && Vector3.Distance(mirrored.Curve.End, stub.Curve.End) < 1e-3f,
                "a client never heard the section go");
    }

    [Fact]
    public void ThePlayersWheelTurnsTheEndTheServerLays()
    {
        using var ana = Connect("Ana");
        var player = PlayerOf(ana);
        var rail = ContentRegistry.RequireItem("rail").Id;
        player.Inventory.Add(rail, 40);
        player.Inventory.PickBlock(rail);
        var origin = new Vector3(MathF.Floor(player.Position.X) + 0.3f, _groundY, MathF.Floor(player.Position.Z) + 0.3f);
        WaitForGround(origin);
        var eye = origin + new Vector3(0f, Camera.EyeHeight, 0f);
        var graph = _world.Railway.Graph;

        // The start is turned by nothing, the end by a notch: only the end heads elsewhere than the straight line
        ClickAt(ana, player, eye, origin + new Vector3(2f, 0f, 0f));
        TickFor(5);
        var on = new Vector3(8f, 0f, 0f);
        player.Position = eye + on;
        Intent(ana, WorldIntent.RailTurn(eye + on, Vector3.UnitX, 1));
        ClickAt(ana, player, eye + on, origin + on + new Vector3(5f, 0f, 0f));
        TickUntil(() => graph.Spans.Count == 1, "the turned span was never laid");
        var span = graph.Spans.Values.Single();
        Assert.Equal(0, TrackHeading.Nearest(graph.Node(span.NodeA)!.Yaw));
        Assert.Equal(1, TrackHeading.Nearest(graph.Node(span.NodeB)!.Yaw));

        // Laying it spent the turn
        Assert.Equal(0, _world.Railway.Clicks.TurnOf(player.Context));
    }

    [Fact]
    public void GeneratedTrackAndItsCartAreLaidByTheServerAndReachEveryClient()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var origin = new Vector3(MathF.Floor(anaPlayer.Position.X) + 0.5f, _groundY, MathF.Floor(anaPlayer.Position.Z) + 0.5f);
        var column = ((int)MathF.Floor(origin.X) >> Chunk.SizeShift, (int)MathF.Floor(origin.Z) >> Chunk.SizeShift);
        var span = new GeneratedSpan(origin, 0f, 0f, origin + new Vector3(12f, 0f, 0f), 0f, 0f, TrackLook.Old, CartKind.Chest);
        var layout = TrackGenerator.Layout;
        // The layout may plan a whole station: the server's tick must not wait for it
        var askedOnTheTick = false;
        var tick = Environment.CurrentManagedThreadId;
        TrackGenerator.Layout = (cx, cz) =>
        {
            if (Environment.CurrentManagedThreadId == tick) askedOnTheTick = true;
            return (cx, cz) == column ? [span] : [];
        };
        try
        {
            WaitForGround(origin);
            var graph = _world.Railway.Graph;
            TickUntil(() => graph.Spans.Values.Any(s => s.Look == TrackLook.Old), "the server never laid the generated span");
            Assert.False(askedOnTheTick);
            var laid = graph.Spans.Values.Single(s => s.Look == TrackLook.Old);
            var cart = Assert.Single(_world.Railway.Carts.Carts, c => c.SpanId == laid.Id);
            Assert.Equal(CartKind.Chest, cart.Kind);

            foreach (var client in new[] { ana, bo })
            {
                var inbox = _inboxes[client];
                TickUntil(() => inbox.Track.Spans.ContainsKey(laid.Id) && inbox.Carts.Any(c => c.Id == cart.Id),
                    "a client never got the generated span and its cart");
                Assert.Equal(TrackLook.Old, inbox.Track.Spans[laid.Id].Look);
                Assert.Equal(CartKind.Chest, inbox.Carts.Single(c => c.Id == cart.Id).Kind);
            }
        }
        finally
        {
            TrackGenerator.Layout = layout;
        }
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

    [Fact]
    public void AChestCartIsSharedRefusedOutOfReachAndSpillsItsLoadOnce()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        using var cy = Connect("Cy");
        var (anaPlayer, boPlayer, cyPlayer) = (PlayerOf(ana), PlayerOf(bo), PlayerOf(cy));
        var origin = new Vector3(MathF.Floor(anaPlayer.Position.X) + 0.5f, _groundY, MathF.Floor(anaPlayer.Position.Z) + 0.5f);
        WaitForGround(origin);
        var graph = _world.Railway.Graph;
        var line = graph.AddSpan(graph.AddNode(origin, 0f, 0f), 1, graph.AddNode(origin + new Vector3(16f, 0f, 0f), 0f, 0f),
            -1, TrackLook.New, 8);
        var cart = _world.Railway.Carts.Add(CartKind.Chest, graph, line, 6f)!;
        var target = ChestTarget.OfCart(cart.Id);
        var lift = new Vector3(0f, Camera.EyeHeight, 0f);
        var anaEye = cart.Position + new Vector3(0f, 0f, 2f) + lift;
        var boEye = cart.Position + new Vector3(0f, 0f, -2f) + lift;

        // Ana and Bo both look in; Cy, out of reach, is refused
        OpenCart(ana, anaPlayer, anaEye, cart.Id);
        OpenCart(bo, boPlayer, boEye, cart.Id);
        Assert.Equal(target, _inboxes[ana].Chest);
        Assert.Equal(target, _inboxes[bo].Chest);
        OpenCart(cy, cyPlayer, cart.Position + new Vector3(0f, 0f, 20f) + lift, cart.Id);
        Assert.Null(_inboxes[cy].Contents);
        Assert.Null(cyPlayer.OpenChest);

        // Ana puts some stone in, Bo takes part of it out, and each sees the other's move
        var stone = ContentRegistry.RequireBlock("stone").Id;
        anaPlayer.Inventory.Add(stone, 6);
        var boBefore = boPlayer.Inventory.CountFor(stone);
        Send(ana, NetMessage.ChestMove, w => ChestNetCodec.WriteMove(w, ChestMove.DepositStack(stone, 0)));
        TickUntil(() => _inboxes[bo].Contents?.CountOf(stone) == 6, "Bo never saw Ana's stone go in");
        Send(bo, NetMessage.ChestMove, w => ChestNetCodec.WriteMove(w, ChestMove.Withdraw(0, 2)));
        TickUntil(() => _inboxes[ana].Contents?.CountOf(stone) == 4, "Ana never saw Bo take some");
        Assert.Equal(boBefore + 2, boPlayer.Inventory.CountFor(stone));

        // Cy, who never opened it, moves nothing
        cyPlayer.Position = anaEye;
        Send(cy, NetMessage.ChestMove, w => ChestNetCodec.WriteMove(w, ChestMove.Withdraw(0, 0)));
        TickFor(10);
        Assert.Equal(4, cart.Chest!.CountOf(stone));

        // Breaking it closes it for both viewers and spills the load once: no stone is made or lost
        int StoneHeld() => _world.Drops.CountOf(stone)
                           + new[] { anaPlayer, boPlayer, cyPlayer }.Sum(p => p.Inventory.CountFor(stone));
        var before = StoneHeld() + cart.Chest.CountOf(stone);
        for (var hit = 0; hit < RailConfig.HitsToBreak; hit++)
            Intent(ana, WorldIntent.CartStrike(anaEye, -Vector3.UnitZ, cart.Id));
        TickUntil(() => _world.Railway.Carts.Find(cart.Id) == null, "the blows never broke the cart");
        TickUntil(() => _inboxes[ana].Contents == null && _inboxes[bo].Contents == null, "a viewer's panel never closed");
        Assert.Null(anaPlayer.OpenChest);
        Assert.Null(boPlayer.OpenChest);
        Assert.Equal(before, StoneHeld());
        Assert.Null(cart.Chest);
    }
}
