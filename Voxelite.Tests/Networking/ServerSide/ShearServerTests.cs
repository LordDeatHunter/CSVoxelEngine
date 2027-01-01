using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Shearing a cloud sheep over a loopback server: a click with a knife takes the fleece and drops the wool, on every
/// client's sheep; a click with anything else, or on a bare sheep, does not.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ShearServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private static ushort Wool => ContentRegistry.RequireItem(CloudSheep.WoolItem).Id;

    private bool Click(NetworkClient client, ServerPlayer player, Vector3 at)
    {
        var inbox = _server.InboxOf(client);
        _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(at - player.Position), null));
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the click was never answered");
        return inbox.Results[seq];
    }

    private int WoolLying => _server.World.Drops.Where(d => d.BlockId == Wool).Sum(d => d.Count);

    [Fact]
    public void AKnifeTakesTheFleeceOnceForEverybody()
    {
        var (client, player) = _server.Mage("Ana");
        player.Creative = false;
        var sheep = (CloudSheep)_server.Spawn(player, 2f, entity: CloudSheep.EntityName);

        // A branch does nothing to it
        var branch = ContentRegistry.RequireItem("branch").Id;
        player.Inventory.Add(branch, 1, autoEquip: false);
        player.Inventory.EquipStackable(1, branch);
        player.Inventory.Select(1);
        Click(client, player, sheep.Position);
        Assert.True(sheep.IsWoolly);

        var flint = ContentRegistry.RequireItem("flint_knife").Id;
        Assert.True(player.Inventory.Add(flint));
        Assert.True(player.Inventory.PickBlock(flint));
        Assert.True(Click(client, player, sheep.Position));
        Assert.False(sheep.IsWoolly);
        Assert.InRange(WoolLying, CloudSheepConfig.WoolMin, CloudSheepConfig.WoolMax);

        var bare = sheep.NetPosture;
        _server.TickUntil(() => _server.InboxOf(client).Entities.Any(e => e.Kind == NetEntityKind.CloudSheep && e.ItemId == bare),
            "the bare sheep never reached the client");

        var lying = WoolLying;
        Click(client, player, sheep.Position);
        Assert.Equal(lying, WoolLying);
    }
}
