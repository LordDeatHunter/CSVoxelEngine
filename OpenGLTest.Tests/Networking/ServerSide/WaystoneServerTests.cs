using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Waystones over a loopback server: a client's right-click (its Use intent) discovers a waystone on the server, which
/// tells that client what to show and makes the first player to activate it its only renamer; each client's rows follow
/// the registry; a trip is judged by the server (standing at a waystone, discovered, not lost, mana over half unless
/// creative), drains the pool, holds the traveler until the destination has loaded without ever correcting the states
/// it sends meanwhile, and lands it beside the destination with a correction.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WaystoneServerTests : IDisposable
{
    private const int FloorY = 10;
    private const int Reach = 48;

    private static readonly (int X, int Y, int Z) Home = (0, FloorY + 1, 0);
    private static readonly (int X, int Y, int Z) Far = (400, FloorY + 1, 0);

    private readonly World _world;
    private readonly GameServer _server;
    private readonly GatedWorldSource _source;
    private readonly Dictionary<NetworkClient, Inbox> _inboxes = new(ReferenceEqualityComparer.Instance);

    public WaystoneServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var flatSource = new FlatWorldSource(-Reach, Reach, -Reach, Reach, FloorY, ContentRegistry.RequireBlock("stone").Id,
            Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _source = new GatedWorldSource(flatSource, (Far.X / Chunk.Size, Far.Y / Chunk.Size, Far.Z / Chunk.Size));
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, spawn: EyeBeside(Home),
            worldSource: _source);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        _source.Release();
        _server.Dispose();
        _world.SaveAndDispose();
        _source.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>What one client received about waystones, its intents and its position.</summary>
    private sealed class Inbox
    {
        public int Seq;
        public readonly List<WaystoneOpened> Opened = [];
        public readonly List<WaystoneNetRow> Rows = [];
        public int RowMessages;
        public readonly Dictionary<int, bool> Results = new();
        public readonly List<(int Seq, Vector3 Eye)> Corrections = [];
        public readonly List<int> ManaSeen = [];

        public void Drain(NetworkClient client)
        {
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                switch (reader.Message)
                {
                    case NetMessage.WaystoneOpened:
                        Opened.Add(WaystoneNetCodec.ReadOpened(reader));
                        break;
                    case NetMessage.WaystoneRows:
                        WaystoneNetCodec.ReadRows(reader, Rows);
                        RowMessages++;
                        break;
                    case NetMessage.IntentResult:
                    {
                        var seq = reader.ReadInt();
                        Results[seq] = reader.ReadBool();
                        break;
                    }
                    case NetMessage.PlayerCorrection:
                    {
                        var seq = reader.ReadInt();
                        Corrections.Add((seq, reader.ReadVector3()));
                        break;
                    }
                    case NetMessage.PlayerStatus:
                        ManaSeen.Add(PlayerStatusCodec.Read(reader).Mana);
                        break;
                }
            }
        }

        public WaystoneNetRow RowAt((int X, int Y, int Z) cell) => Rows.Find(r => (r.X, r.Y, r.Z) == cell);
    }

    /// <summary>Blocks only the destination chunk fill for the controlled trip publication schedule.</summary>
    private sealed class GatedWorldSource(IWorldSource inner, (int X, int Y, int Z) gatedChunk) : IWorldSource, IDisposable
    {
        private readonly ManualResetEventSlim _release = new(false);
        private int _armed;
        private int _blockedFillCount;

        public int BlockedFillCount => Volatile.Read(ref _blockedFillCount);

        public void Arm() => Volatile.Write(ref _armed, 1);

        public void Release() => _release.Set();

        public bool Supplies(int chunkX, int chunkZ) => inner.Supplies(chunkX, chunkZ);

        public ColumnData GetColumn(int chunkX, int chunkZ) => inner.GetColumn(chunkX, chunkZ);

        public bool IsReady(int chunkX, int chunkZ) => inner.IsReady(chunkX, chunkZ);

        public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain) => inner.TryGet(chunkX, chunkZ, out terrain);

        public void Fill(Chunk chunk)
        {
            var position = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
            if (position == gatedChunk && Volatile.Read(ref _armed) != 0)
            {
                Interlocked.Increment(ref _blockedFillCount);
                if (!_release.Wait(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException("The controlled waystone destination fill was not released.");
            }

            inner.Fill(chunk);
        }

        public void Dispose() => _release.Dispose();
    }

    private static Vector3 EyeBeside((int X, int Y, int Z) waystone) =>
        new(waystone.X + 0.5f, waystone.Y + Camera.EyeHeight + 0.02f, waystone.Z + 2.5f);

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
        foreach (var (client, inbox) in _inboxes) inbox.Drain(client);
    }

    private void TickUntil(Func<bool> done, string what, double dt = 0.02)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 60) Tick(dt);
        Assert.True(done(), what);
    }

    private bool Loaded((int X, int Y, int Z) c) => _world.GetChunkManager().TryGetCell(c.X, c.Y, c.Z, out _, out _);

    /// <summary>Stands the player beside a waystone cell, waits for it to load and builds the waystone there (a Mossy
    /// Waystone unless <paramref name="block"/> names another, both halves with <paramref name="state"/>).</summary>
    private void BuildBeside(NetworkClient client, (int X, int Y, int Z) waystone, BlockType? block = null, byte state = 0)
    {
        PlayerOf(client).Teleport(EyeBeside(waystone));
        TickUntil(() => Loaded(waystone), $"the chunk of {waystone} never loaded");
        var chunk = _world.GetChunkManager().ChunkAt(waystone.X, waystone.Y, waystone.Z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(waystone.X, waystone.Y, waystone.Z);
        var lower = block ?? ContentRegistry.RequireBlock("waystone_surface");
        chunk.SetBlockRaw(lx, ly, lz, lower.Id, state);
        chunk.SetBlockRaw(lx, ly + 1, lz, lower.UpperHalfId, state);
    }

    /// <summary>Sends one world intent with the client's next sequence id and waits for its result.</summary>
    private bool Intent(NetworkClient client, WorldIntent intent, double dt = 0.02)
    {
        var inbox = _inboxes[client];
        var seq = ++inbox.Seq;
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, seq, intent);
            client.Send(writer.ToArray());
        }
        TickUntil(() => inbox.Results.ContainsKey(seq), $"intent #{seq} was never answered", dt);
        return inbox.Results[seq];
    }

    /// <summary>A right-click on the waystone from where the player stands, aimed at the middle of its shaft.</summary>
    private bool Activate(NetworkClient client, (int X, int Y, int Z) waystone)
    {
        var eye = PlayerOf(client).Position;
        var aim = Vector3.Normalize(new Vector3(waystone.X + 0.5f, waystone.Y + 0.6f, waystone.Z + 0.5f) - eye);
        return Intent(client, WorldIntent.Use(eye, aim, new Vector3(waystone.X, waystone.Y, waystone.Z)));
    }

    private bool Trip(NetworkClient client, (int X, int Y, int Z) to, double dt = 0.02) =>
        Intent(client, WorldIntent.Waystone(PlayerOf(client).Position, Vector3.UnitX, to), dt);

    private void Rename(NetworkClient client, (int X, int Y, int Z) cell, string name)
    {
        using var writer = new PacketWriter(NetMessage.WaystoneRename);
        WaystoneNetCodec.WriteRename(writer, cell, name);
        client.Send(writer.ToArray());
    }

    private static void SendState(NetworkClient client, Vector3 eye, int ack)
    {
        using var writer = new PacketWriter(NetMessage.PlayerState);
        writer.Write(eye).Write(0f).Write(0f).Write((byte)0).Write(ack).Write((byte)0).Write(float.NaN).Write((byte)0).Write((byte)0)
            .Write((byte)0);
        client.Send(writer.ToArray());
    }

    [Fact]
    public void AClientHoldingABlockDiscoversTheWaystoneInsteadOfPlacingAgainstIt()
    {
        var alice = Connect("Alice");
        BuildBeside(alice, Home);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var inventory = PlayerOf(alice).Inventory;
        Assert.True(inventory.Add(stone, 4));
        Assert.True(inventory.PickBlock(stone));
        var before = inventory.CountFor(stone);

        Assert.True(Activate(alice, Home));
        Assert.Equal(Home, Assert.Single(_inboxes[alice].Opened).Cell);
        Assert.True(inventory.Waystones.Contains(Home.X, Home.Y, Home.Z));
        Assert.Equal(before, inventory.CountFor(stone));
        // The aimed face of the shaft looks toward the player: nothing went down in front of it
        Assert.NotEqual(stone, _world.GetChunkManager().GetBlockGlobal(Home.X, Home.Y, Home.Z + 1));
    }

    [Fact]
    public void TheFirstPlayerToActivateAWaystoneDiscoversItAndIsItsOnlyRenamer()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        BuildBeside(alice, Home);
        PlayerOf(bob).Teleport(EyeBeside(Home));

        Assert.True(Activate(alice, Home));
        var found = Assert.Single(_inboxes[alice].Opened);
        Assert.Equal(Home, found.Cell);
        Assert.True(found.NewToPlayer);
        Assert.True(found.MayRename);
        Assert.True(PlayerOf(alice).Inventory.Waystones.Contains(Home.X, Home.Y, Home.Z));
        Assert.Equal(found.Name, _world.Waystones.Peek(Home.X, Home.Y, Home.Z)!.Name);
        TickUntil(() => _inboxes[alice].RowAt(Home).Name == found.Name, "the discoverer's rows never listed it");
        Assert.True(_inboxes[alice].RowAt(Home).MayRename);

        // A second player discovers the same waystone under the same name, and may not rename it
        Assert.True(Activate(bob, Home));
        var bobFound = Assert.Single(_inboxes[bob].Opened);
        Assert.True(bobFound.NewToPlayer);
        Assert.False(bobFound.MayRename);
        Assert.Equal(found.Name, bobFound.Name);
        TickUntil(() => _inboxes[bob].RowAt(Home).Name == found.Name, "the second player's rows never listed it");

        // Activating it again is no longer a discovery: the client opens the list
        Assert.True(Activate(alice, Home));
        Assert.False(_inboxes[alice].Opened[^1].NewToPlayer);

        // The second player's rename is refused, and answered with the rows as they stand
        var bobRows = _inboxes[bob].RowMessages;
        Rename(bob, Home, "Bobland");
        TickUntil(() => _inboxes[bob].RowMessages > bobRows, "the refused rename was never answered");
        Assert.Equal(found.Name, _world.Waystones.Peek(Home.X, Home.Y, Home.Z)!.Name);
        Assert.Equal(found.Name, _inboxes[bob].RowAt(Home).Name);

        // The first discoverer's rename is sanitized, and reaches every player who knows the waystone
        Rename(alice, Home, "  Home   Base ");
        TickUntil(() => _inboxes[bob].RowAt(Home).Name == "Home Base", "the rename never reached the other player");
        Assert.Equal("Home Base", _world.Waystones.Peek(Home.X, Home.Y, Home.Z)!.Name);
        TickUntil(() => _inboxes[alice].RowAt(Home).Name == "Home Base", "the renamer's rows never took the name");
        // The other player's own list, which its map labels waystones from, takes the name too
        Assert.True(PlayerOf(bob).Inventory.Waystones.TryGetName(Home.X, Home.Y, Home.Z, out var known));
        Assert.Equal("Home Base", known);
    }

    [Fact]
    public void ATripDrainsTheManaHoldsTheTravelerUntilTheDestinationLoadsAndLandsItBesideIt()
    {
        var alice = Connect("Alice");
        var inbox = _inboxes[alice];
        BuildBeside(alice, Far);
        Assert.True(Activate(alice, Far));
        Assert.True(Loaded(Far));
        // Far is live, so no generation for its chunk can already be in flight. Arm before moving away; after the
        // unload removes its queued key, every re-generation route must cross this source Fill gate.
        _source.Arm();
        BuildBeside(alice, Home);
        Assert.True(Activate(alice, Home));
        TickUntil(() => !Loaded(Far), "the far waystone's chunk never unloaded");
        var player = PlayerOf(alice);
        player.Status.Mana.Refill();

        // A zero-delta pump still streams asynchronously. Hold the exact destination chunk at the existing source seam
        // so the accepted result and mana packet are observed while arrival cells are provably still unloaded.
        Assert.Null(_world.SaveStore);
        try
        {
            Assert.True(Trip(alice, Far, dt: 0));
            Assert.Equal(0f, player.Status.Mana.Current);
            TickUntil(() => inbox.ManaSeen.Contains(0), "the drained pool never reached the client", dt: 0);
            TickUntil(() => _source.BlockedFillCount > 0, "the destination chunk fill never reached the gate", dt: 0);
            Assert.False(Loaded(Far));
            Assert.Equal(WaystoneArrivalStatus.Unloaded,
                WaystoneArrival.Find(new ChunkArrivalCells(_world.GetChunkManager()), Far).Status);

            // Held over the destination while it loads, immune: stale home states move nothing and are not corrected;
            // the one correction of the trip remains its landing.
            var trip = Assert.IsType<WaystoneArrivalHold>(player.WaystoneTrip);
            Assert.True(player.IsImmune);
            Assert.Equal(trip.HoldEye, player.Position);
            var correctionsBefore = inbox.Corrections.Count;
            for (var i = 0; i < 10; i++)
            {
                SendState(alice, EyeBeside(Home), ack: 0);
                Tick(0);
                Assert.Equal(WaystoneArrivalStatus.Unloaded,
                    WaystoneArrival.Find(new ChunkArrivalCells(_world.GetChunkManager()), Far).Status);
            }
            Assert.Equal(correctionsBefore, inbox.Corrections.Count);
            Assert.Equal(trip.HoldEye, player.Position);
            Assert.Equal(0f, player.Status.Mana.Current);

            _source.Release();
            TickUntil(() => WaystoneArrival.Find(new ChunkArrivalCells(_world.GetChunkManager()), Far).Status
                == WaystoneArrivalStatus.Found, "the destination landing cells never became available");
            TickUntil(() =>
            {
                SendState(alice, EyeBeside(Home), ack: 0);
                return inbox.Corrections.Count > correctionsBefore;
            }, "the traveler never landed");
            for (var i = 0; i < 10; i++) Tick(0.02);
            Assert.Equal(correctionsBefore + 1, inbox.Corrections.Count);
            Assert.Null(player.WaystoneTrip);
            var (seq, eye) = inbox.Corrections[^1];
            Assert.Equal(player.Position, eye);
            var feet = eye.Y - Camera.EyeHeight;
            Assert.InRange(feet, Far.Y - 0.01f, Far.Y + 0.1f);
            var away = new Vector2(eye.X - (Far.X + 0.5f), eye.Z - (Far.Z + 0.5f)).Length();
            Assert.InRange(away, 0.5f, WaystoneArrival.SearchRadius * 1.5f);

            // Once the client acks the landing its states count again, and standing there is legal.
            SendState(alice, eye, seq);
            for (var i = 0; i < 10; i++) Tick(0.02);
            Assert.Equal(seq, inbox.Corrections[^1].Seq);
            Assert.Equal(eye, player.Position);
        }
        finally
        {
            _source.Release();
        }
    }

    [Fact]
    public void ATripIsRefusedWithoutEnoughManaUnlessCreativeAndOnlyFromAWaystoneThePlayerStandsAt()
    {
        var alice = Connect("Alice");
        var inbox = _inboxes[alice];
        (int X, int Y, int Z) other = (Home.X + 6, Home.Y, Home.Z);
        BuildBeside(alice, other);
        Assert.True(Activate(alice, other));
        BuildBeside(alice, Home);
        Assert.True(Activate(alice, Home));
        var player = PlayerOf(alice);

        // Exactly half the pool is not more than half; no time passes, so it does not regenerate past it
        player.Status.Mana.Restore(player.Status.Mana.Max / 2f);
        var mana = player.Status.Mana.Current;
        Assert.False(Trip(alice, other, dt: 0));
        Assert.Equal(mana, player.Status.Mana.Current);
        Assert.Null(player.WaystoneTrip);

        // A creative traveler goes free
        player.Creative = true;
        var corrections = inbox.Corrections.Count;
        Assert.True(Trip(alice, other, dt: 0));
        Assert.Equal(mana, player.Status.Mana.Current);
        TickUntil(() => inbox.Corrections.Count > corrections, "the creative traveler never landed");
        player.Creative = false;

        // Having landed, the player stands at no waystone it activated: a trip home is refused until it activates one
        player.Status.Mana.Refill();
        Assert.False(Trip(alice, Home));
        Assert.True(player.Status.Mana.MoreThanHalf);

        // Far from the waystone it activated, a trip is refused too
        Assert.True(Activate(alice, other));
        player.Teleport(EyeBeside(other) + new Vector3(0f, 0f, 30f));
        Assert.False(Trip(alice, Home));
        Assert.True(player.Status.Mana.MoreThanHalf);
    }

    [Fact]
    public void APyramidWaystoneReachesItsClientUnderItsPatternedNameAndLandsTravelersLookingItsWay()
    {
        var alice = Connect("Alice");
        var inbox = _inboxes[alice];
        var tomb = ContentRegistry.RequireBlock("waystone_pyramid");
        (int X, int Y, int Z) other = (Home.X + 6, Home.Y, Home.Z);
        // Facing east (+X), the way its travelers look
        const byte east = 3;
        BuildBeside(alice, other, tomb, east);

        // The server names it in its block's pattern, and the client's popup and rows carry that name
        Assert.True(Activate(alice, other));
        var found = inbox.Opened[^1];
        var at = tomb.WaystoneName!.IndexOf("{name}", StringComparison.Ordinal);
        Assert.StartsWith(tomb.WaystoneName[..at], found.Name);
        Assert.EndsWith(tomb.WaystoneName[(at + "{name}".Length)..], found.Name);
        Assert.Equal(found.Name, _world.Waystones.Peek(other.X, other.Y, other.Z)!.Name);
        TickUntil(() => inbox.RowAt(other).Name == found.Name, "the client's rows never carried the patterned name");

        // A trip there lands the traveler ahead of it, looking its way
        BuildBeside(alice, Home);
        Assert.True(Activate(alice, Home));
        var player = PlayerOf(alice);
        player.Creative = true;
        var corrections = inbox.Corrections.Count;
        Assert.True(Trip(alice, other, dt: 0));
        TickUntil(() => inbox.Corrections.Count > corrections, "the traveler never landed");
        var (_, eye) = inbox.Corrections[^1];
        Assert.True(eye.X > other.X + 1f, "the traveler did not land ahead of the stone");
        Assert.True(Vector3Utils.FromYaw(player.Yaw).X > 0.99f, "the traveler does not look the stone's way");
    }

    [Fact]
    public void ATripToAnUndiscoveredOrLostWaystoneIsRefused()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        (int X, int Y, int Z) other = (Home.X + 6, Home.Y, Home.Z);
        BuildBeside(alice, other);
        Assert.True(Activate(alice, other));
        BuildBeside(alice, Home);
        Assert.True(Activate(alice, Home));
        PlayerOf(bob).Teleport(EyeBeside(Home));
        Assert.True(Activate(bob, Home));

        // Bob never found the other waystone
        Assert.False(Trip(bob, other));
        Assert.True(PlayerOf(bob).Status.Mana.MoreThanHalf);

        // Broken, it stays in Alice's list, lost, and cannot be traveled to
        var chunk = _world.GetChunkManager().ChunkAt(other.X, other.Y, other.Z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(other.X, other.Y, other.Z);
        chunk.SetBlockRaw(lx, ly, lz, 0, 0);
        TickUntil(() => _inboxes[alice].RowAt(other).Lost, "the loss never reached the discoverer's rows");
        Assert.False(_inboxes[alice].RowAt(other).MayRename);
        Assert.False(Trip(alice, other));
        Assert.True(PlayerOf(alice).Status.Mana.MoreThanHalf);
    }

    [Fact]
    public void PaperBindsToADiscoveredWaystoneAndTheScrollDiscoversItOnceForAnotherPlayer()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        BuildBeside(alice, Home);
        var paper = ContentRegistry.RequireItem("papyrus_paper").Id;
        var scroll = ContentRegistry.RequireItem("waystone_scroll").Id;
        var writer = PlayerOf(alice).Inventory;
        Assert.True(writer.AddToHand(paper));
        Assert.True(writer.AddToHand(paper));

        // A waystone she does not know is discovered as with anything else in hand, and the paper stays paper
        Assert.True(Activate(alice, Home));
        Assert.Single(_inboxes[alice].Opened);
        Assert.Equal(2, writer.CountFor(paper));

        // Now each sheet becomes a scroll of its own, and the waystone's screen stays shut
        Assert.True(Activate(alice, Home));
        Assert.Equal((1, 1), (writer.CountFor(paper), writer.CountFor(scroll)));
        Assert.True(Activate(alice, Home));
        Assert.Equal((0, 2), (writer.CountFor(paper), writer.CountFor(scroll)));
        Assert.Single(_inboxes[alice].Opened);
        Assert.Equal(scroll, writer.HeldItem?.Id);

        // Read by someone who knows the waystone it does nothing and is kept
        Assert.False(Read(alice));
        Assert.Equal(2, writer.CountFor(scroll));

        // Read by someone who does not, it discovers the waystone and leaves the bare paper
        var reader = PlayerOf(bob).Inventory;
        Assert.True(reader.AddLifted(writer.GetToolStack(writer.SelectedToolInstance)!));
        Assert.True(Read(bob));
        Assert.True(reader.Waystones.Contains(Home.X, Home.Y, Home.Z));
        Assert.Equal((1, 0), (reader.CountFor(paper), reader.CountFor(scroll)));
        TickUntil(() => _inboxes[bob].RowAt(Home).Name == _world.Waystones.Peek(Home.X, Home.Y, Home.Z)!.Name,
            "the reader's rows never listed the waystone");
        Assert.False(_inboxes[bob].RowAt(Home).MayRename);
    }

    /// <summary>A right-click at nothing, overhead, with what is in hand.</summary>
    private bool Read(NetworkClient client) => Intent(client, WorldIntent.Use(PlayerOf(client).Position, Vector3.UnitY, null));
}
