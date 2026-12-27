using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>The [E] panel's right-click equip.</summary>
public sealed class RowEquipTests
{
    public RowEquipTests() => TestContent.EnsureLoaded();

    // One kind of each way to hold a thing: a block, a stackable item, a tool, a lantern (a block held as an instance) and gear
    public static TheoryData<string> CatalogKinds => new() { "stone", "item/coal", "item/iron_bucket", "lantern", "" };

    // The id a catalog kind names, "" being any piece of gear
    private static ushort IdOf(string kind) =>
        kind.Length == 0 ? ItemRegistry.All.OfType<GearItem>().First().Id : ContentRegistry.Require(kind);

    [Theory]
    [MemberData(nameof(CatalogKinds))]
    public void ACreativeRowOfSomethingNotOwnedIsGrantedAndEquippedAndTheServerFollowsOnlyACreativePlayer(string kind)
    {
        var id = IdOf(kind);
        Inventory client = Inventory.Empty(), server = Inventory.Empty(), refusing = Inventory.Empty();
        Assert.True(RowEquip.NeedsGrant(client, id, 0));

        Assert.True(client.Add(id, 1, autoEquip: false));
        Assert.False(RowEquip.NeedsGrant(client, id, 0));
        var equip = RowEquip.ApplyGranted(client, id);
        Assert.NotNull(equip);
        Assert.Equal(1, client.CountFor(id));
        Assert.True(EquippedMark.Of(client, id, 0).IsEquipped);

        // The two intents the click sends, replayed for a player the server lets be creative and for one it does not
        foreach (var intent in new[] { InventoryIntent.CreativeGrant(id, 1), equip!.Value })
        {
            Assert.True(InventoryIntentRules.Apply(server, intent, creative: true));
            InventoryIntentRules.Apply(refusing, intent, creative: false);
        }
        Assert.Equal(1, server.CountFor(id));
        Assert.Equal(EquippedMark.Of(client, id, 0), EquippedMark.Of(server, id, 0));
        Assert.Equal(0, refusing.CountFor(id));
        Assert.False(EquippedMark.Of(refusing, id, 0).IsEquipped);
    }

    [Fact]
    public void NothingThePlayerDoesNotOwnIsEquipped()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        var gear = ItemRegistry.All.OfType<GearItem>().First();

        Assert.Null(RowEquip.Apply(inventory, stone, 0));
        Assert.Null(RowEquip.Apply(inventory, bucket, 0));
        Assert.Null(RowEquip.Apply(inventory, gear.Id, 0));
        Assert.Equal(0, inventory.IdAt(inventory.SelectedIndex));
        Assert.Empty(inventory.Equipment.Worn());
    }
}
