using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A block's damage over a loopback server: what several players deal to one block adds up, everyone is told, a block let
/// go of is picked up where it was left and heals once nobody touches it, and it never passes to another block.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SharedBreakServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private static Item Pickaxe => ContentRegistry.RequireItem("primitive_pickaxe");

    private static float Hit => Mining.BlockDamage(Pickaxe);

    private static float Gap => Mining.BlockHitGapSeconds(Pickaxe);

    private static float Hardness => Mining.HardnessOf(CastingServer.Stone, 0);

    private (NetworkClient Client, ServerPlayer Player) Miner(string name)
    {
        var (client, player) = _server.SurvivalMage(name);
        Assert.True(player.Inventory.Add(Pickaxe.Id));
        Assert.True(player.Inventory.PickBlock(Pickaxe.Id));
        Assert.True(Mining.CanMine(CastingServer.Stone, player.Inventory.HeldItem, 0));
        return (client, player);
    }

    // A stone standing on the floor two blocks ahead of the player
    private Vector3 StoneAhead(ServerPlayer player)
    {
        var cell = new Vector3(MathF.Floor(player.Position.X) + 2, _server.FloorY + 1, MathF.Floor(player.Position.Z));
        SetStone(cell, CastingServer.Stone);
        return cell;
    }

    private void SetStone(Vector3 cell, ushort id) => _server.SetCell((int)cell.X, (int)cell.Y, (int)cell.Z, id);

    private ushort IdAt(Vector3 cell) =>
        _server.World.GetChunkManager().GetBlockGlobal((int)cell.X, (int)cell.Y, (int)cell.Z);

    private float DamageAt(Vector3 cell) =>
        _server.World.GetChunkManager().Wear.DamageOf((int)cell.X, (int)cell.Y, (int)cell.Z, CastingServer.Stone);

    private bool Send(NetworkClient client, Func<Vector3, WorldIntent> intent, ServerPlayer player, Vector3 cell)
    {
        _server.Send(client, intent(Vector3.Normalize(cell + new Vector3(0.5f) - player.Position)));
        var seq = _server.InboxOf(client).Seq;
        _server.TickUntil(() => _server.InboxOf(client).Results.ContainsKey(seq), "the intent was never answered");
        return _server.InboxOf(client).Results[seq];
    }

    private bool Start(NetworkClient client, ServerPlayer player, Vector3 cell) =>
        Send(client, aim => WorldIntent.BreakStart(player.Position, aim, cell), player, cell);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoPlayersBreakABlockInATimeOneCannot(bool together)
    {
        var (client, miner) = Miner("Ana");
        var (helperClient, helper) = Miner("Bo");
        using var _1 = client;
        using var _2 = helperClient;
        var cell = StoneAhead(miner);
        var alone = BreakProgress.RequiredSeconds(Hardness, Hit, Gap);
        Assert.True(alone > 3 * Gap, "the stone should take several hits");

        Assert.True(Start(client, miner, cell));
        if (together) Assert.True(Start(helperClient, helper, cell));
        _server.TickFor(alone * 0.65);
        Send(client, aim => WorldIntent.BreakComplete(miner.Position, aim, cell), miner, cell);

        Assert.Equal(together, IdAt(cell) == BlockType.Air);
    }

    [Fact]
    public void ABlockLetGoOfKeepsItsDamageForEveryoneAWhile()
    {
        var (client, miner) = Miner("Ana");
        var (watcherClient, watcher) = Miner("Bo");
        using var _1 = client;
        using var _2 = watcherClient;
        var cell = StoneAhead(miner);

        Assert.True(Start(client, miner, cell));
        _server.TickFor(Gap * 1.5);
        // Heard hit by hit, while the miner is still at it
        _server.TickUntil(() => _server.InboxOf(watcherClient).BlockDamage.Any(c => c.X == (int)cell.X && c.Hit > 0f),
            "the watcher never heard of a hit");
        Assert.DoesNotContain(_server.InboxOf(client).BlockDamage, c => c.Hit > 0f);
        Assert.True(Send(client, aim => WorldIntent.BreakAbort(miner.Position, aim, cell, Hardness), miner, cell));
        var kept = DamageAt(cell);
        Assert.InRange(kept, Hit, Hardness - 1e-4f);
        Assert.Equal(CastingServer.Stone, IdAt(cell));

        // Another player goes on from it
        Assert.True(Start(watcherClient, watcher, cell));
        Assert.True(DamageAt(cell) > kept);
        Assert.True(Send(watcherClient, aim => WorldIntent.BreakAbort(watcher.Position, aim, cell, 0f), watcher, cell));

        _server.TickFor(PlayerConfig.BlockWearSeconds + NetworkConfig.NetBlockWearGraceSeconds + 0.5);
        Assert.Equal(0f, DamageAt(cell));
    }

    [Fact]
    public void AWideTrunksRowIsChoppedTogetherForEveryone()
    {
        var chunks = _server.World.GetChunkManager();
        var (client, chopper) = Miner("Ana");
        var (watcherClient, _) = Miner("Bo");
        using var _1 = client;
        using var _2 = watcherClient;
        var axe = ContentRegistry.RequireItem("primitive_axe");
        Assert.True(chopper.Inventory.Add(axe.Id));
        Assert.True(chopper.Inventory.PickBlock(axe.Id));

        // The near side of a three-wide trunk standing on the floor two blocks ahead, facing the player down X
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        var hit = StoneAhead(chopper);
        for (var dx = 0; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var core = dx == 1 && dz == 0;
            StampedTree.WriteCell(chunks, ((int)hit.X + dx, (int)hit.Y, (int)hit.Z + dz), log, WoodState.Encode(
                WoodState.FullCube, core ? WoodState.ParentRoot : dx == 0 ? 3 : dz > 0 ? 0 : 1, !core));
        }
        var row = Enumerable.Range(-1, 3).Select(dz => hit + new Vector3(0, 0, dz)).ToList();
        float ChopAt(Vector3 c) => chunks.ChopDamage.TryGet((int)c.X, (int)c.Y, (int)c.Z, out var e) ? e.Damage : 0f;

        // Let go after a hit or two: the row has shared them evenly and everyone is told of each block
        Assert.True(Start(client, chopper, hit));
        _server.TickFor(Mining.BlockHitGapSeconds(axe, log, 1f) * 1.5);
        Assert.True(Send(client, aim => WorldIntent.BreakAbort(chopper.Position, aim, hit, float.MaxValue), chopper, hit));
        var kept = ChopAt(hit);
        Assert.True(kept > 0f);
        Assert.All(row, c => Assert.Equal(kept, ChopAt(c), 3));
        foreach (var inbox in new[] { _server.InboxOf(client), _server.InboxOf(watcherClient) })
            _server.TickUntil(() => row.All(c => inbox.BlockDamage.Any(d =>
                d.X == (int)c.X && d.Z == (int)c.Z && MathF.Abs(d.Damage - ChopAt(c)) < 1e-3f)), "a client never heard of the row");

        // One block's time is not enough for a row of three; its own is, and it takes the whole row but nothing behind it
        var hardness = Mining.HardnessOf(log, WoodState.Encode(WoodState.FullCube, 3, true));
        var share = Mining.BlockDamage(axe, log) / 3f;
        var gap = Mining.BlockHitGapSeconds(axe, log, 1f);
        var alone = BreakProgress.RequiredSeconds(hardness, share * 3f, gap, kept);
        var shared = BreakProgress.RequiredSeconds(hardness, share, gap, kept);
        Assert.True(shared > alone + 2 * gap);
        Assert.True(Start(client, chopper, hit));
        _server.TickFor(alone);
        Assert.False(Send(client, aim => WorldIntent.BreakComplete(chopper.Position, aim, hit), chopper, hit));
        Assert.All(row, c => Assert.Equal(log, IdAt(c)));

        var rest = BreakProgress.RequiredSeconds(hardness, share, gap, ChopAt(hit));
        Assert.True(Start(client, chopper, hit));
        _server.TickFor(rest + 0.1);
        Assert.True(Send(client, aim => WorldIntent.BreakComplete(chopper.Position, aim, hit), chopper, hit));
        Assert.All(row, c => Assert.NotEqual(log, IdAt(c)));
        Assert.Equal(log, IdAt(hit + Vector3.UnitX));
    }

    [Fact]
    public void AnotherBlockInTheCellStartsWhole()
    {
        var chunks = _server.World.GetChunkManager();
        var (client, miner) = Miner("Ana");
        using var _1 = client;
        var cell = StoneAhead(miner);
        Assert.True(Start(client, miner, cell));
        Assert.True(DamageAt(cell) > 0f);

        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        SetStone(cell, dirt);
        Assert.Equal(0f, chunks.Wear.DamageOf((int)cell.X, (int)cell.Y, (int)cell.Z, dirt));
        _server.TickFor(0.1);
        Assert.Empty(chunks.Wear.Blocks);
    }

    [Fact]
    public void AWorldWithNobodyInItStandsStillUntilSomebodyJoins()
    {
        var world = _server.World;
        void Run(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                _server.Server.UpdateWorld(0.02);
                _server.Server.Pump(0.02);
            }
        }

        // The spawn may still be settling at first: that much runs with nobody in
        for (var i = 0; i < 2000 && !world.LocalPlayer.SpawnSettled; i++) Run(1);
        Assert.True(world.LocalPlayer.SpawnSettled);
        var stopped = world.Now;
        Run(50);
        Assert.Equal(stopped, world.Now);

        using var client = _server.Connect("Ana");
        Run(50);
        var played = world.Now;
        Assert.True(played > stopped);

        client.Dispose();
        _server.TickUntil(() => _server.Server.ClientCount == 0, "the player never left");
        var left = world.Now;
        Run(50);
        Assert.Equal(left, world.Now);
    }
}
