using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>
/// The [E] panel's right-click equip: one right-click wears gear or puts a tool or a stackable into the selected hotbar
/// slot, a second one undoes it, the intent it returns mirrors the change, and nothing the player does not own is
/// equipped, but for a creative row, which grants one first.
/// </summary>
public sealed class RowEquipTests
{
    public RowEquipTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ARightClickWearsGearAndASecondOneTakesItOff()
    {
        var inventory = Inventory.Empty();
        var gear = ItemRegistry.All.OfType<GearItem>().First();
        Assert.True(inventory.Add(gear.Id));
        var instance = inventory.GearEntries().Single().InstanceId;

        var wear = RowEquip.Apply(inventory, gear.Id, instance);
        Assert.True(inventory.Equipment.IsEquipped(instance));
        Assert.Equal(NetInventoryAction.EquipGear, wear?.Action);
        Assert.Equal(inventory.Equipment.SlotOf(instance), wear?.Slot);

        var takeOff = RowEquip.Apply(inventory, gear.Id, instance);
        Assert.False(inventory.Equipment.IsEquipped(instance));
        Assert.Equal(NetInventoryAction.UnequipGear, takeOff?.Action);
    }

    [Fact]
    public void ARightClickPutsAnOwnedStackableIntoTheSelectedSlotAndASecondOneClearsIt()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.True(inventory.Add(stone, 3));
        inventory.Select(4);

        var equip = RowEquip.Apply(inventory, stone, 0);
        Assert.Equal(stone, inventory.IdAt(4));
        Assert.Equal(4, equip?.Slot);

        Assert.NotNull(RowEquip.Apply(inventory, stone, 0));
        Assert.Equal(0, inventory.IdAt(4));
    }

    [Fact]
    public void ShiftClickingABoundSlotTakesItOffTheHotbarAndKeepsTheItem()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.True(inventory.Add(stone, 3));
        inventory.Select(4);
        RowEquip.Apply(inventory, stone, 0);

        var intent = RowEquip.Unbind(inventory, 4);

        Assert.Equal(0, inventory.IdAt(4));
        Assert.Equal(3, inventory.CountFor(stone));
        Assert.Equal(4, intent?.Slot);
    }

    [Fact]
    public void ShiftClickingAnEmptySlotChangesNothingAndSendsNothing()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.True(inventory.Add(stone, 3));
        var emptySlot = Enumerable.Range(0, Inventory.SlotCount).First(i => inventory.IdAt(i) == 0);
        var before = Enumerable.Range(0, Inventory.SlotCount).Select(inventory.IdAt).ToArray();

        Assert.Null(RowEquip.Unbind(inventory, emptySlot));
        Assert.Equal(before, Enumerable.Range(0, Inventory.SlotCount).Select(inventory.IdAt));
    }

    [Fact]
    public void ARowNamingAToolKindEquipsItsOwnedInstance()
    {
        var inventory = Inventory.Empty();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(bucket));
        inventory.Select(2);

        // A creative catalog row names the kind, not an instance
        Assert.NotNull(RowEquip.Apply(inventory, bucket, 0));
        Assert.Equal(inventory.ToolEntries().Single().InstanceId, inventory.ToolInstanceAt(2));
    }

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
    public void AGrantedBlockStaysOnTheSlotThatStillShowedIt()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        // The slot of a stack that ran out goes on showing it
        inventory.EquipStackable(inventory.SelectedIndex, stone);
        Assert.True(RowEquip.NeedsGrant(inventory, stone, 0));

        Assert.True(inventory.Add(stone, 1, autoEquip: false));
        RowEquip.ApplyGranted(inventory, stone);
        Assert.Equal(stone, inventory.IdAt(inventory.SelectedIndex));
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

    [Fact]
    public void ADropPutsTheRowIntoThatSlotAndNeverTogglesItOff()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(stone, 3, autoEquip: false));
        Assert.True(inventory.Add(bucket, autoEquip: false));
        var tool = inventory.ToolEntries().Single().InstanceId;

        var drop = RowEquip.DropOnHotbar(inventory, stone, 0, 6);
        Assert.Equal(stone, inventory.IdAt(6));
        Assert.Equal(6, drop?.Slot);
        Assert.NotNull(RowEquip.DropOnHotbar(inventory, bucket, tool, 2));
        Assert.Equal(tool, inventory.ToolInstanceAt(2));

        // Dropped again onto the slot that already shows it: nothing changes, nothing is sent
        Assert.Null(RowEquip.DropOnHotbar(inventory, stone, 0, 6));
        Assert.Null(RowEquip.DropOnHotbar(inventory, bucket, tool, 2));
        Assert.Equal(stone, inventory.IdAt(6));
        Assert.Equal(tool, inventory.ToolInstanceAt(2));
    }

    [Fact]
    public void GearDropsIntoAFittingEquipmentSlotOrOntoTheHotbarWhichTakesItOff()
    {
        var inventory = Inventory.Empty();
        var gear = ItemRegistry.All.OfType<GearItem>().First();
        Assert.True(inventory.Add(gear.Id));
        var instance = inventory.GearEntries().Single().InstanceId;
        var fits = Enumerable.Range(0, GearConfig.EquipmentSlotCount).First(s => GearSlots.Fits(gear.Info.Slot, s));
        var misfit = Enumerable.Range(0, GearConfig.EquipmentSlotCount).First(s => !GearSlots.Fits(gear.Info.Slot, s));

        Assert.Null(RowEquip.DropOnEquipment(inventory, gear.Id, instance, misfit));
        Assert.False(inventory.Equipment.IsEquipped(instance));

        var wear = RowEquip.DropOnEquipment(inventory, gear.Id, instance, fits);
        Assert.Equal(NetInventoryAction.EquipGear, wear?.Action);
        Assert.Equal(fits, inventory.Equipment.SlotOf(instance));
        Assert.Null(RowEquip.DropOnEquipment(inventory, gear.Id, instance, fits));

        Assert.Equal(NetInventoryAction.Equip, RowEquip.DropOnHotbar(inventory, gear.Id, instance, 0)?.Action);
        Assert.Equal(instance, inventory.ToolInstanceAt(0));
        Assert.False(inventory.Equipment.IsEquipped(instance));
    }

    [Fact]
    public void AGrantThatDoesNotAutoEquipStaysOffTheHotbarWhileAPickupLandsOnIt()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;

        Assert.True(inventory.Add(stone, 5, autoEquip: false));
        Assert.True(inventory.Add(bucket, autoEquip: false));
        Assert.False(inventory.ContainsInHotbar(stone));
        Assert.False(inventory.ContainsInHotbar(bucket));

        Assert.True(inventory.Add(dirt));
        Assert.True(inventory.ContainsInHotbar(dirt));
    }

    [Fact]
    public void TheEquippedMarkReadsTheHotbarAndWhatIsWornForEveryKindOfRow()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        var gear = ItemRegistry.All.OfType<GearItem>().First();
        Assert.True(inventory.Add(stone, 2, autoEquip: false));
        Assert.True(inventory.Add(bucket, autoEquip: false));
        Assert.True(inventory.Add(gear.Id));
        var tool = inventory.ToolEntries().Single().InstanceId;
        var piece = inventory.GearEntries().Single().InstanceId;

        Assert.False(EquippedMark.Of(inventory, stone, 0).IsEquipped);
        Assert.False(EquippedMark.Of(inventory, bucket, tool).IsEquipped);
        Assert.False(EquippedMark.Of(inventory, gear.Id, piece).IsEquipped);

        inventory.EquipStackable(3, stone);
        inventory.EquipTool(9, tool);
        Assert.True(inventory.Equipment.TryEquipAuto(piece));

        // A tab's own rows name the instance; a catalog row or a search hit may name only the kind
        Assert.Equal(3, EquippedMark.Of(inventory, stone, 0).HotbarSlot);
        Assert.Equal(9, EquippedMark.Of(inventory, bucket, tool).HotbarSlot);
        Assert.Equal(9, EquippedMark.Of(inventory, bucket, 0).HotbarSlot);
        Assert.True(EquippedMark.Of(inventory, gear.Id, piece).Worn);
        Assert.True(EquippedMark.Of(inventory, gear.Id, 0).Worn);
        Assert.Equal("worn", EquippedMark.Of(inventory, gear.Id, 0).CountLabel("1"));
        Assert.Equal("0", EquippedMark.HotbarKey(9));
    }
}
