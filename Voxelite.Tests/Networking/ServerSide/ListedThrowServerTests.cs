using System;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The Q key over the open [E] panel, over a loopback server: the hovered item leaves the player's own inventory for the
/// ground, one unit, a chosen count or all of it, in hand or not, and only what the player holds.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ListedThrowServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private bool Accepted(NetworkClient client, InventoryIntent intent)
    {
        var inbox = _server.InboxOf(client);
        var seq = ++inbox.Seq;
        using var writer = new PacketWriter(NetMessage.InventoryRequest);
        writer.Write(seq);
        InventoryIntentCodec.Write(writer, intent);
        client.Send(writer.ToArray());
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the throw was never answered");
        return inbox.Results[seq];
    }

    [Fact]
    public void AChosenCountThrowsThatManyAndNeverMoreThanIsHeld()
    {
        var (client, player) = _server.Mage("Ana");
        using var _ = client;
        var inventory = player.Inventory;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        Assert.True(inventory.Add(dirt, 10, autoEquip: false));
        int Thrown() => _server.World.Drops.CountOf(dirt);

        Assert.True(Accepted(client, InventoryIntent.DropItem(dirt, 0, 3)));
        Assert.Equal(7, inventory.CountFor(dirt));

        // Fewer than one is no throw at all
        Assert.False(Accepted(client, InventoryIntent.DropItem(dirt, 0, 0)));
        Assert.False(Accepted(client, InventoryIntent.DropItem(dirt, 0, -5)));
        Assert.Equal(7, inventory.CountFor(dirt));

        // A request for more than the player holds throws what it holds, and nothing comes from nowhere
        var before = Thrown();
        Assert.True(Accepted(client, InventoryIntent.DropItem(dirt, 0, 500)));
        Assert.Equal(0, inventory.CountFor(dirt));
        Assert.True(Thrown() - before <= 7);
        Assert.False(Accepted(client, InventoryIntent.DropItem(dirt, 0, 1)));
    }
}
