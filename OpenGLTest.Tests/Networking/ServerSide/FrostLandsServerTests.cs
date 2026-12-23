using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The frost lands' mobs over a loopback server: everything a yeti does is decided by the server and reaches a client
/// through what is already on the wire. Its attacks arrive as its attack count moving (which the client's mirror plays
/// as the clips), its roar as the cold gauge in the client's status, its boulder as a projectile entry, and its blow as
/// the health the status carries. A frost wisp and a frost stalker arrive as their own kinds, the wisp's bolt as a
/// projectile entry and its cold on the gauge, the stalker's crouch and pounce as its attack count.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FrostLandsServerTests : IDisposable
{
    private const int FloorY = 10;
    private const int Reach = 48;

    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, Inbox> _inboxes = new(ReferenceEqualityComparer.Instance);

    public FrostLandsServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        // A temperate floor, so the only cold on a gauge is a mob's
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

    /// <summary>What one client was told about the mobs near it and about its own body.</summary>
    private sealed class Inbox
    {
        public readonly HashSet<int> YetiAttackCounts = [];
        public readonly HashSet<int> Boulders = [];
        public readonly HashSet<int> Bolts = [];
        public readonly HashSet<int> StalkerAttackCounts = [];
        public bool SawWisp;
        public int LowestHealth = int.MaxValue;
        public int HighestCold;

        public void Drain(NetworkClient client, ushort boulderItem, ushort boltItem)
        {
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                switch (reader.Message)
                {
                    case NetMessage.EntityList:
                    {
                        var count = reader.ReadInt();
                        for (var i = 0; i < count; i++)
                        {
                            var entity = NetEntityCodec.Read(reader);
                            if (entity.Kind == NetEntityKind.Yeti) YetiAttackCounts.Add(entity.Ammo);
                            if (entity.Kind == NetEntityKind.Projectile && entity.ItemId == boulderItem)
                                Boulders.Add(entity.Id);
                            if (entity.Kind == NetEntityKind.Projectile && entity.ItemId == boltItem) Bolts.Add(entity.Id);
                            if (entity.Kind == NetEntityKind.FrostStalker) StalkerAttackCounts.Add(entity.Ammo);
                            SawWisp |= entity.Kind == NetEntityKind.FrostWisp;
                        }
                        break;
                    }
                    case NetMessage.PlayerStatus:
                    {
                        var status = PlayerStatusCodec.Read(reader);
                        LowestHealth = Math.Min(LowestHealth, status.Health);
                        HighestCold = Math.Max(HighestCold, status.Cold);
                        break;
                    }
                }
            }
        }
    }

    private NetworkClient Connect(string name)
    {
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 60.0);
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

    private void TickUntil(Func<bool> done, string what)
    {
        var boulder = ContentRegistry.RequireItem(Yeti.BoulderItemName).Id;
        var bolt = ContentRegistry.RequireItem(FrostWisp.BoltItemName).Id;
        // Bounded in simulated time, so a loaded machine only makes the test slower; the wall clock is a last resort
        var sw = Stopwatch.StartNew();
        for (var simulated = 0.0; !done() && simulated < 90 && sw.Elapsed.TotalMinutes < 5; simulated += 0.02)
        {
            _world.Update(0.02, null);
            _server.Pump(0.02);
            Thread.Sleep(2);
            foreach (var (client, inbox) in _inboxes) inbox.Drain(client, boulder, bolt);
        }
        Assert.True(done(), $"{what}; {Describe()}");
    }

    // What the server holds when a wait runs out: every animal's kind, place, health and attack count
    private string Describe()
    {
        var lines = new List<string>();
        foreach (var animal in _world.Wildlife)
            lines.Add($"{animal.Kind} at {animal.Position:0.0} hp {animal.Health} attacks {animal.AttackCount} dying {animal.IsDying} asleep {animal.IsAsleep} grounded {animal.IsGrounded}");
        foreach (var client in _inboxes.Keys)
        {
            lines.Add(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player)
                ? $"player at {player.Position:0.0} hp {player.Health} immune {player.IsImmune}"
                : $"player gone, client {client.Status}");
        }
        return string.Join(" | ", lines);
    }

    [Fact]
    public void AClientSeesAYetisAttacksAndItsBoulderAndIsChilledAndHit()
    {
        using var client = Connect("Hunter");
        var player = PlayerOf(client);
        var inbox = _inboxes[client];
        var eye = player.Position;

        // In reach of its roar, and far enough for it to throw before it has walked up
        var distance = (YetiConfig.ThrowMinBlocks + YetiConfig.RoarRadiusBlocks) * 0.5f;
        var feet = new Vector3(eye.X + distance, FloorY + 1, eye.Z);
        TickUntil(() => _world.GetChunkManager().TryGetCell((int)feet.X, FloorY, (int)feet.Z, out _, out _),
            "the ground under the yeti never loaded");
        Assert.True(_world.SpawnEntity(Yeti.EntityName, feet));

        TickUntil(() => inbox.YetiAttackCounts.Count >= 3, "the client never saw the yeti start two attacks");
        TickUntil(() => inbox.HighestCold > 0, "the roar never reached the client's cold gauge");
        TickUntil(() => inbox.Boulders.Count > 0, "the client never saw a boulder in the air");
        TickUntil(() => inbox.LowestHealth < PlayerHealth.MaxHealth, "the client was never told it was hit");
        Assert.True(player.Health < PlayerHealth.MaxHealth, "the hit should be the server's");
    }

    [Fact]
    public void AClientSeesAFrostWispItsBoltAndItsColdAndAFrostStalkersPounce()
    {
        using var client = Connect("Hunter");
        var player = PlayerOf(client);
        var inbox = _inboxes[client];
        var eye = player.Position;
        var wispAt = new Vector3(eye.X + FrostMobConfig.WispBoltRangeBlocks * 0.6f, FloorY + 1, eye.Z);
        var stalkerAt = new Vector3(eye.X, FloorY + 1, eye.Z + FrostMobConfig.StalkerPounceRangeBlocks * 0.8f);
        TickUntil(() => _world.GetChunkManager().TryGetCell((int)wispAt.X, FloorY, (int)wispAt.Z, out _, out _)
                        && _world.GetChunkManager().TryGetCell((int)stalkerAt.X, FloorY, (int)stalkerAt.Z, out _, out _),
            "the ground under the mobs never loaded");
        Assert.True(_world.SpawnEntity(FrostWisp.EntityName, wispAt));
        Assert.True(_world.SpawnEntity(JungleStalker.FrostEntityName, stalkerAt));

        TickUntil(() => inbox.SawWisp, "the client never saw the frost wisp");
        TickUntil(() => inbox.Bolts.Count > 0, "the client never saw a frost bolt in the air");
        TickUntil(() => inbox.HighestCold > 0, "the wisp's cold never reached the client's gauge");
        // A crouch, then a pounce: two attacks started on the server
        TickUntil(() => inbox.StalkerAttackCounts.Count >= 3, "the client never saw the stalker crouch and pounce");
        TickUntil(() => inbox.LowestHealth < PlayerHealth.MaxHealth, "the client was never told it was hit");
    }
}
