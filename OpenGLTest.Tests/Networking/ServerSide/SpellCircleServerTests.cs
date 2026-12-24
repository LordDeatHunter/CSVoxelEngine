using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Quests;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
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

/// <summary>
/// Spell circles over a loopback server with two clients: the server decides a bind (the filled orbs are spent and as
/// many empty ones come back; a refused bind changes nothing), a held spray hurts a mob there while the other client
/// is shown its stream on the caster's staff, and the news of a first cast goes to the caster alone, once.
/// </summary>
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

    private void TickFor(double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.02) Tick(0.02);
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

    private void Cast(NetworkClient client, Vector3 eye, Vector3 aim)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_inboxes[client].Seq, WorldIntent.Cast(eye, aim, 0));
        client.Send(writer.ToArray());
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

    // A circle the spray form casts, and its reading
    private static SpellReading Spray()
    {
        foreach (var aspect in Catalog.Base)
            if (CircleCompiler.TryCompile(SpellCircle.Of(aspect), out var reading, out _)
                && SpellForms.Of(reading.Form.Form) is { } form && form.Channel(reading).Form == ChannelForm.Stream)
                return reading;
        throw new InvalidOperationException("no base aspect casts a stream");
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

    // A mage with the spray bound for free, a big slime a few blocks ahead of it, and the aim at the slime
    private (NetworkClient Client, ServerPlayer Player, SpellReading Reading, Mob Slime) SprayAtASlime()
    {
        var (client, player) = Mage("Mage");
        var reading = Spray();
        Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(player.Inventory, 0, reading.Circle, creative: true));
        var eye = player.Position;
        Assert.True(_world.SpawnEntity("slime", new Vector3(eye.X + 2.5f, _floorY + 1f, eye.Z), SlimeSize.Max));
        return (client, player, reading, Assert.Single(_world.Slimes));
    }

    private void HoldUntil(NetworkClient client, ServerPlayer player, Mob target, Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 60)
        {
            var eye = player.Position;
            Cast(client, eye, Vector3.Normalize(target.Position + new Vector3(0f, 0.4f, 0f) - eye));
            Tick(0.02);
        }
        Assert.True(done(), what);
    }

    [Fact]
    public void AHeldSprayHurtsAMobAndTheOthersAreShownItsStreamOnTheCastersStaff()
    {
        using var watcher = Connect("Watcher");
        var (client, player, reading, slime) = SprayAtASlime();
        using var _ = client;
        var health = slime.Health;
        var watching = _inboxes[watcher];

        HoldUntil(client, player, slime, () => slime.Health < health, "the spray never hurt the slime");
        HoldUntil(client, player, slime,
            () => watching.ListedStaff.TryGetValue("Mage", out var staff) && staff.Channel.Form == ChannelForm.Stream,
            "the watcher was never shown the stream");

        // The watcher draws it from the mage's staff with what the list says: the spell's own sprite, color and cone
        var shown = watching.ListedStaff["Mage"].Channel;
        Assert.Equal(SpellLook.SpriteOf(reading), shown.Sprite);
        Assert.True(Vector3.Distance(SpellLook.ColorOf(reading), shown.ColorSrgb) < 0.01f);
        Assert.True(shown.Spread > 0f && shown.Range > 0f);

        // Letting go ends it for the others
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, ++_inboxes[client].Seq, WorldIntent.UseRelease(player.Position, Vector3.UnitX));
            client.Send(writer.ToArray());
        }
        TickUntil(() => !watching.ListedStaff["Mage"].Channel.IsHeld, "the released stream is still listed");
    }

    [Fact]
    public void AFirstCastIsToldToTheCasterAloneAndOnlyOnce()
    {
        using var watcher = Connect("Watcher");
        var (client, player, reading, slime) = SprayAtASlime();
        using var _ = client;
        var own = _inboxes[client];
        Assert.False(player.Inventory.Arcana.KnowsSpell(reading.Key));

        HoldUntil(client, player, slime, () => own.Discoveries.Count > 0, "the caster was never told of its discovery");
        // Many more deliveries of the same spell
        var health = slime.Health;
        HoldUntil(client, player, slime, () => slime.IsDead || slime.Health < health, "the spray stopped landing");
        TickFor(0.3);

        Assert.Equal(reading.Key, Assert.Single(own.Discoveries));
        Assert.True(SpellCircle.TryParse(own.Discoveries[0], out var told));
        Assert.True(CircleCompiler.TryCompile(told, out var again, out var _));
        Assert.Equal(reading.Key, again.Key);
        Assert.True(player.Inventory.Arcana.KnowsSpell(reading.Key));
        Assert.Empty(_inboxes[watcher].Discoveries);
        Assert.False(PlayerOf(watcher).Inventory.Arcana.KnowsSpell(reading.Key));
    }
}
