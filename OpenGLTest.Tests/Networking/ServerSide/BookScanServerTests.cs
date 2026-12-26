using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Tests.Magic.Book;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The Codex Arcana over a loopback server with two clients: each gets its own study when it joins, the server judges
/// every scan (a block held long enough counts once; one out of reach, out of sight, let go too soon, without the
/// book in hand or of a moment that is not there is refused), an item's study keeps the item, a learned aspect grows
/// the scanner's mana pool, only the scanner gets
/// the changed study and the guide page the scan opened, and the others are shown the gesture.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BookScanServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly int _floorY;
    private readonly Dictionary<NetworkClient, List<ArcanaSaveData>> _studies = new(ReferenceEqualityComparer.Instance);
    // The inventory snapshots each client was sent, which carry what its player discovered
    private readonly Dictionary<NetworkClient, List<PlayerSaveData.InventoryData>> _inventories = new(ReferenceEqualityComparer.Instance);
    // The mana max each client was last told
    private readonly Dictionary<NetworkClient, int> _maxMana = new(ReferenceEqualityComparer.Instance);
    private int _seq;

    public BookScanServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        _floorY = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, _floorY,
            Stone, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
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

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;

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
        _studies[client] = [];
        _inventories[client] = [];
        return client;
    }

    private void Tick(double dt)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        foreach (var (client, studies) in _studies)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                // Read once: the property takes the id off the payload
                var message = reader.Message;
                if (message == NetMessage.ArcanaStudy) studies.Add(ArcanaStudyCodec.Decode(reader.ReadBytes()));
                else if (message == NetMessage.InventoryState)
                {
                    reader.ReadInt();
                    _inventories[client].Add(InventoryNetCodec.Decode(reader.ReadBytes()));
                }
                else if (message == NetMessage.PlayerStatus) _maxMana[client] = PlayerStatusCodec.Read(reader).MaxMana;
            }
    }

    private void TickUntil(Func<bool> done, string what)
    {
        // A generous deadline: other sessions load this machine, and a tick can take a long while
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 90) Tick(0.02);
        Assert.True(done(), what);
    }

    private void TickFor(double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.02) Tick(0.02);
    }

    private ServerPlayer PlayerOf(NetworkClient client)
    {
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return player;
    }

    private bool Loaded(int x, int y, int z) => _world.GetChunkManager().GetBlockGlobal(x, y, z) == Stone;

    // A joined reader with the book in hand, the chunks around it loaded
    private (NetworkClient Client, ServerPlayer Player) Reader(string name)
    {
        var client = Connect(name);
        var player = PlayerOf(client);
        BookScanRulesTests.HoldBook(player.Inventory);
        var feet = player.Position;
        TickUntil(() => Loaded((int)MathF.Floor(feet.X), _floorY, (int)MathF.Floor(feet.Z)), "the floor under the reader loaded");
        TickUntil(() => _studies[client].Count > 0, "the joining player was sent its study");
        return (client, player);
    }

    // The floor cell `ahead` blocks in front of the player, and the aim that rests on its top
    private (ScanTarget Target, Vector3 Aim) FloorAhead(ServerPlayer player, int ahead)
    {
        var x = (int)MathF.Floor(player.Position.X) + ahead;
        var z = (int)MathF.Floor(player.Position.Z);
        var target = ScanTarget.Block(Stone, x, _floorY, z)!.Value;
        return (target, Vector3.Normalize(new Vector3(x + 0.5f, _floorY + 1f, z + 0.5f) - player.Position));
    }

    private void Send(NetworkClient client, WorldIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_seq, intent);
        client.Send(writer.ToArray());
    }

    // The whole gesture: the hold begun, kept for `held` seconds of the server's clock, then completed. Every
    // completion is answered with the study, so the answer is what the test waits for.
    private void Scan(NetworkClient client, ServerPlayer player, ScanTarget target, Vector3 aim, double held)
    {
        var answers = _studies[client].Count;
        if (target.Kind != ScanTargetKind.Item)
        {
            Send(client, WorldIntent.Scan(player.Position, aim, target, complete: false));
            TickFor(held);
        }
        Send(client, WorldIntent.Scan(player.Position, aim, target, complete: true));
        TickUntil(() => _studies[client].Count > answers, "the server answered the scan with the study");
    }

    private static double FullHold => BookConfig.ScanSeconds + 0.3;

    [Fact]
    public void AHeldScanCountsOnceAndOnlyTheScannerGetsTheStudyWhileTheOtherSeesTheGesture()
    {
        var (reader, player) = Reader("Reader");
        using var _ = reader;
        var (watcher, other) = Reader("Watcher");
        using var __ = watcher;
        var (target, aim) = FloorAhead(player, 1);
        Assert.NotEmpty(ArcanaSources.ForThing(target.Thing));
        // Both joined with a study of their own, empty so far
        Assert.Empty(_studies[reader][^1].Scanned ?? []);
        var watcherAnswers = _studies[watcher].Count;

        Send(reader, WorldIntent.Scan(player.Position, aim, target, complete: false));
        TickUntil(() => player.LastAction == NetPlayerAction.BookScan, "the others are shown the scanning pose");
        TickFor(FullHold);
        var answers = _studies[reader].Count;
        Send(reader, WorldIntent.Scan(player.Position, aim, target, complete: true));
        TickUntil(() => _studies[reader].Count > answers, "the scanner was sent its changed study");

        Assert.Contains(target.Thing, player.Inventory.Arcana.Scanned);
        Assert.Contains(target.Thing, _studies[reader][^1].Scanned!);
        Assert.Contains(player.LastAction, new[] { NetPlayerAction.BookPage, NetPlayerAction.BookLearned });
        // The study is the scanner's own
        Assert.Equal(watcherAnswers, _studies[watcher].Count);
        Assert.DoesNotContain(target.Thing, other.Inventory.Arcana.Scanned);

        // The same thing again changes nothing
        var version = player.Inventory.Arcana.Version;
        var progress = ArcanaRegistry.Catalog.Base.Select(a => player.Inventory.Arcana.Progress(a, 1)).ToArray();
        Scan(reader, player, target, aim, FullHold);
        Assert.Equal(version, player.Inventory.Arcana.Version);
        Assert.Equal(progress, ArcanaRegistry.Catalog.Base.Select(a => player.Inventory.Arcana.Progress(a, 1)).ToArray());
        Assert.Equal(NetPlayerAction.BookLower, player.LastAction);
    }

    [Fact]
    public void TheServerRefusesAScanOutOfReachOutOfSightTooFastOrWithoutTheBook()
    {
        var (reader, player) = Reader("Reader");
        using var _ = reader;
        var study = player.Inventory.Arcana;

        // Let go too soon
        var (near, aim) = FloorAhead(player, 1);
        Scan(reader, player, near, aim, 0.1);
        Assert.Empty(study.Scanned);

        // Out of reach: the aim is true, the cell too far
        var (far, farAim) = FloorAhead(player, (int)World.InteractionReach + 6);
        TickUntil(() => Loaded(far.X, far.Y, far.Z), "the far cell loaded");
        Scan(reader, player, far, farAim, FullHold);
        Assert.Empty(study.Scanned);

        // Out of sight: another block stands on the cell, so the ray rests on that one
        var chunk = _world.GetChunkManager().ChunkAt(near.X, near.Y + 1, near.Z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(near.X, near.Y + 1, near.Z);
        chunk.SetBlockRaw(lx, ly, lz, Dirt, 0);
        Scan(reader, player, near, aim, FullHold);
        Assert.Empty(study.Scanned);
        chunk.SetBlockRaw(lx, ly, lz, 0, 0);

        // Without the book in hand
        var bookSlot = player.Inventory.SelectedIndex;
        player.Inventory.Select(bookSlot + 1);
        Assert.False(HeldBook.IsHeld(player.Inventory));
        Scan(reader, player, near, aim, FullHold);
        Assert.Empty(study.Scanned);

        // And with all of it right, the same scan stands
        player.Inventory.Select(bookSlot);
        Scan(reader, player, near, aim, FullHold);
        Assert.Contains(near.Thing, study.Scanned);
    }

    // Whether the newest snapshot a client was sent holds the thing as discovered
    private bool IsKnownOn(NetworkClient client, ushort id)
    {
        if (_inventories[client].Count == 0) return false;
        var mirror = Inventory.Empty();
        mirror.Import(_inventories[client][^1]);
        return mirror.Knows(id);
    }

    [Fact]
    public void AScanOpensTheGuidePageForTheScannerAloneEvenOfAThingStudiedBefore()
    {
        var (reader, player) = Reader("Reader");
        using var _ = reader;
        var (watcher, other) = Reader("Watcher");
        using var __ = watcher;
        var (target, aim) = FloorAhead(player, 1);
        Assert.False(player.Inventory.Knows(Stone));

        // A refused scan opens nothing, and the client that opened the page too soon is told so
        var snapshots = _inventories[reader].Count;
        Scan(reader, player, target, aim, 0.1);
        Assert.False(player.Inventory.Knows(Stone));
        TickUntil(() => _inventories[reader].Count > snapshots, "the refused scanner was sent its inventory");
        Assert.False(IsKnownOn(reader, Stone));

        // Studied, but never discovered: the scan is no news to the study and still opens the page
        var studies = _studies[reader].Count;
        player.Inventory.Arcana.Scan(target.Thing);
        Assert.False(player.Inventory.Knows(Stone));
        TickUntil(() => _studies[reader].Count > studies, "the changed study was sent, so the next one answers the scan");
        Scan(reader, player, target, aim, FullHold);
        Assert.True(player.Inventory.Knows(Stone));
        TickUntil(() => IsKnownOn(reader, Stone), "the scanner's client was told of the page");
        Assert.False(other.Inventory.Knows(Stone));
        Assert.False(IsKnownOn(watcher, Stone));
    }

    [Fact]
    public void AMomentThatIsNotThereIsRefusedAndAnItemsStudyKeepsTheItem()
    {
        var (reader, player) = Reader("Reader");
        using var _ = reader;
        var study = player.Inventory.Arcana;
        var forward = Vector3.UnitX;

        // Standing on the surface, no depth of cave or hell is there to study
        foreach (var id in new[] { "deep_cave", "deep_hell" })
        {
            var moment = ScanTarget.Moment(id)!.Value;
            Scan(reader, player, moment, forward, FullHold);
            Assert.DoesNotContain(moment.Thing, study.Scanned);
        }

        // An item not carried is refused; a carried one is studied at once and stays
        var item = ScanTarget.Item(Dirt)!.Value;
        Assert.NotEmpty(ArcanaSources.ForThing(item.Thing));
        Scan(reader, player, item, forward, 0.0);
        Assert.DoesNotContain(item.Thing, study.Scanned);

        Assert.True(player.Inventory.Add(Dirt, 3));
        var carried = player.Inventory.CountFor(Dirt);
        Scan(reader, player, item, forward, 0.0);
        Assert.Contains(item.Thing, study.Scanned);
        Assert.Equal(carried, player.Inventory.CountFor(Dirt));
        Assert.Contains(item.Thing, _studies[reader][^1].Scanned!);
    }

    [Fact]
    public void ALearnedAspectGrowsTheManaPoolOnTheServerAndItsClientIsTold()
    {
        var (reader, player) = Reader("Reader");
        using var _ = reader;
        var study = player.Inventory.Arcana;
        var before = player.Status.Mana.Max;
        var aspect = ArcanaRegistry.Catalog.Base.MinBy(a => a.Studies)!;
        var carriers = ContentRegistry.ItemIds.Values
            .Where(id => Inventory.CategoryOf(id) == InventoryCategory.Misc && ScanTarget.Item(id) is { } target
                && ArcanaSources.ForThing(target.Thing).Any(a => a.Aspect == aspect))
            .Take(aspect.Studies).ToList();
        Assert.Equal(aspect.Studies, carriers.Count);

        foreach (var id in carriers)
        {
            Assert.False(study.Knows(aspect, 1));
            Assert.True(player.Inventory.Add(id, 1));
            Scan(reader, player, ScanTarget.Item(id)!.Value, Vector3.UnitX, 0.0);
        }

        Assert.True(study.Knows(aspect, 1));
        Assert.True(player.Status.Mana.Max > before);
        Assert.Equal(PlayerMana.MaxFor(study.LearnedCount), player.Status.Mana.Max);
        TickUntil(() => _maxMana.GetValueOrDefault(reader) == player.Status.Mana.Max, "the client was told of the larger pool");
    }
}
