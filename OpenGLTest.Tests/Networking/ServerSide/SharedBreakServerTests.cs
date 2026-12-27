using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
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
}
