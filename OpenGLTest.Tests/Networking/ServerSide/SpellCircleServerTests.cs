using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Quests;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Tests.Magic;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>Spell circles over a loopback server with two clients.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpellCircleServerTests : IDisposable
{
    private sealed class Inbox
    {
        public int Seq;
        public readonly Dictionary<int, bool> Results = new();
        public readonly Dictionary<string, StaffLook> ListedStaff = new();
        public readonly List<string> Discoveries = [];
    }

    private readonly World _world;
    private readonly GameServer _server;
    private readonly int _floorY;
    private readonly Dictionary<NetworkClient, Inbox> _inboxes = new(ReferenceEqualityComparer.Instance);

    public SpellCircleServerTests()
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

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private NetworkClient Connect(string name)
    {
        // A long handshake window: other sessions load this machine
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 30.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 30)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        _inboxes[client] = new Inbox();
        return client;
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
                    case NetMessage.IntentResult:
                        var seq = reader.ReadInt();
                        inbox.Results[seq] = reader.ReadBool();
                        break;
                    case NetMessage.SpellDiscovered:
                        inbox.Discoveries.Add(reader.ReadString());
                        break;
                    case NetMessage.PlayerList:
                        inbox.ListedStaff.Clear();
                        foreach (var listed in PlayerListRecord.ReadAll(reader)) inbox.ListedStaff[listed.Name] = listed.Staff;
                        break;
                }
            }
    }

    private void TickUntil(Func<bool> done, string what)
    {
        // A generous deadline: other sessions load this machine, and a tick can take a long while
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 90) Tick(0.02);
        Assert.True(done(), what);
    }

    private ServerPlayer PlayerOf(NetworkClient client)
    {
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return player;
    }

    // A joined player holding a crystal staff, the floor under it loaded
    private (NetworkClient Client, ServerPlayer Player) Mage(string name)
    {
        var client = Connect(name);
        var player = PlayerOf(client);
        StaffFixture.Hold(player.Inventory, "crystal_staff", out _, out _);
        var feet = player.Position;
        TickUntil(() => _world.GetChunkManager().GetBlockGlobal((int)MathF.Floor(feet.X), _floorY, (int)MathF.Floor(feet.Z)) == Stone,
            "the floor under the mage loaded");
        return (client, player);
    }

    // Sends a bind of `circle` into slot 0 and returns the server's answer
    private bool Bind(NetworkClient client, SpellCircle circle)
    {
        var inbox = _inboxes[client];
        var seq = ++inbox.Seq;
        using (var writer = new PacketWriter(NetMessage.InventoryRequest))
        {
            writer.Write(seq);
            InventoryIntentCodec.Write(writer, InventoryIntent.BindCircle(0, circle.ToText()));
            client.Send(writer.ToArray());
        }
        TickUntil(() => inbox.Results.ContainsKey(seq), "the bind was never answered");
        return inbox.Results[seq];
    }

    private static void Learn(ServerPlayer player, params ArcanaAspect[] aspects) =>
        player.Inventory.Arcana.Import(new ArcanaSaveData { Learned = aspects.Select(a => a.Id).ToList() });

    private static int Count(ServerPlayer player, OrbItem orb) => new InventoryOrbLedger(player.Inventory).CountOf(orb);

    private static void Give(ServerPlayer player, ArcanaOrb orb, int count)
    {
        var id = InventoryOrbLedger.IdOf(OrbItem.Filled(orb));
        Assert.NotNull(id);
        for (var i = 0; i < count; i++) Assert.True(player.Inventory.Add(id.Value));
    }

    // Opens the quest that asks for a bind (its ancestors done) and returns how far its bind requirement has come
    private static Func<int> BindQuestProgress(ServerPlayer player)
    {
        var book = player.Quests.Book;
        var quest = book.Quests.Single(q => q.Requirements.Any(r => r.Kind == QuestRequirementKind.Bind));
        void Open(QuestType opened)
        {
            foreach (var parent in opened.Parents)
            {
                Open(book.Quests[parent]);
                player.Quests.ForceComplete(book.Quests[parent]);
            }
        }
        Open(quest);
        Assert.True(player.Quests.IsUnlocked(quest));
        var requirement = quest.Requirements.ToList().FindIndex(r => r.Kind == QuestRequirementKind.Bind);
        return () => player.Quests.ProgressOf(quest, requirement);
    }

    // A circle of one aspect: its heart and one ring place
    private static SpellCircle Twin(out ArcanaOrb orb)
    {
        orb = new ArcanaOrb(Catalog.Base[0]);
        return SpellCircle.Of(orb.Aspect).With(0, orb);
    }

    [Fact]
    public void TheServerBindsACircleSpendingItsOrbsAndReturningAsManyEmptyOnes()
    {
        var (client, player) = Mage("Mage");
        using var _ = client;
        var circle = Twin(out var orb);
        Learn(player, orb.Aspect);
        var spent = circle.Orbs.Count();
        Give(player, orb, spent + 1);
        var quest = BindQuestProgress(player);

        Assert.True(Bind(client, circle));
        // The quest book counts the bind on the server
        Assert.True(quest() > 0);

        Assert.Equal(circle, HeldCircles.Of(player.Inventory).CircleAt(0));
        Assert.Equal(1, Count(player, OrbItem.Filled(orb)));
        Assert.Equal(spent, Count(player, OrbItem.Empty(orb.Tier)));
    }

    [Fact]
    public void ARefusedBindChangesNothingOnTheServer()
    {
        var (client, player) = Mage("Mage");
        using var _ = client;
        var circle = Twin(out var orb);
        var needed = circle.Orbs.Count();
        var quest = BindQuestProgress(player);

        // The orbs without the knowledge
        Give(player, orb, needed);
        Assert.False(Bind(client, circle));
        Assert.Null(HeldCircles.Of(player.Inventory).CircleAt(0));
        Assert.Equal(needed, Count(player, OrbItem.Filled(orb)));
        Assert.Equal(0, Count(player, OrbItem.Empty(orb.Tier)));

        // The knowledge without enough orbs: one short, and the ones carried stay
        var other = new ArcanaOrb(Catalog.Base[1]);
        Learn(player, orb.Aspect, other.Aspect);
        Assert.False(Bind(client, circle.With(1, other)));
        Assert.Null(HeldCircles.Of(player.Inventory).CircleAt(0));
        Assert.Equal(needed, Count(player, OrbItem.Filled(orb)));
        Assert.Equal(0, Count(player, OrbItem.Empty(orb.Tier)));

        // A circle with nothing in it
        Assert.False(Bind(client, SpellCircle.Empty));
        Assert.Null(HeldCircles.Of(player.Inventory).CircleAt(0));
        Assert.Equal(0, quest());
    }
}
