using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The gear rules: what fits where, that worn gear follows the pool, that the pools keep their own caps, that
/// equipment survives a save and a wire round trip and that what is worn changes the stats it should.
/// </summary>
public sealed class GearTests
{
    public GearTests() => TestContent.EnsureLoaded();

    private static GearItem GearFor(GearSlot slot, int skip = 0) =>
        ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Slot == slot).Skip(skip).First();

    private static int Own(Inventory inventory, GearItem gear)
    {
        Assert.True(inventory.Add(gear.Id));
        return inventory.GearEntries().Last(e => e.ItemId == gear.Id).InstanceId;
    }

    [Fact]
    public void GearStoresInItsOwnPoolAndNeverTheTools()
    {
        var gear = GearFor(GearSlot.Head);
        Assert.Equal(InventoryCategory.Gear, Inventory.CategoryOf(gear.Id));

        var inventory = Inventory.Empty();
        Own(inventory, gear);

        Assert.Equal(1, inventory.UsedOf(InventoryCategory.Gear));
        Assert.Equal(0, inventory.UsedOf(InventoryCategory.Tools));
        Assert.Empty(inventory.ToolEntries());
    }

    [Fact]
    public void ASaveWrittenBeforeTheGrappleSlotRestoresEverySlotInItsPlace()
    {
        var inventory = Inventory.Empty();
        var head = Own(inventory, GearFor(GearSlot.Head));
        var ring = Own(inventory, GearFor(GearSlot.Accessory));
        // The slot list of an older save: armor then accessories, with no entry for the grapple slot
        var saved = new int[GearConfig.GrappleSlotIndex];
        saved[(int)GearSlot.Head] = head;
        saved[GearConfig.GrappleSlotIndex - 1] = ring;

        inventory.Equipment.Restore(saved);

        Assert.Equal(head, inventory.Equipment.InstanceAt((int)GearSlot.Head));
        Assert.Equal(ring, inventory.Equipment.InstanceAt(GearConfig.GrappleSlotIndex - 1));
        Assert.Equal(0, inventory.Equipment.InstanceAt(GearConfig.GrappleSlotIndex));
        Assert.Null(inventory.Equipment.Grapple);
    }

    [Fact]
    public void AGliderSavedInAnAccessorySlotMovesToItsOwnAndASecondOneStaysOwned()
    {
        var inventory = Inventory.Empty();
        var worn = Own(inventory, GearFor(GearSlot.Glider));
        var second = Own(inventory, GearFor(GearSlot.Glider, 1));
        var ring = Own(inventory, GearFor(GearSlot.Accessory));
        var data = inventory.Export();
        // The slot list of a save from when gliders were accessories
        var saved = new int[GearConfig.GliderSlotIndex];
        saved[GearConfig.ArmorSlotCount] = worn;
        saved[GearConfig.ArmorSlotCount + 1] = second;
        saved[GearConfig.ArmorSlotCount + 2] = ring;
        data.Equipped = [.. saved];

        var loaded = Inventory.Empty();
        loaded.Import(data);

        Assert.Equal(GearConfig.GliderSlotIndex, loaded.Equipment.SlotOf(worn));
        Assert.NotNull(loaded.Equipment.Glider);
        Assert.Equal(GearConfig.ArmorSlotCount + 2, loaded.Equipment.SlotOf(ring));
        Assert.False(loaded.Equipment.IsEquipped(second));
        Assert.NotNull(loaded.GetToolStack(second));
    }

    [Fact]
    public void EquippingARefusedThingChangesNothing()
    {
        var inventory = Inventory.Empty();
        var tool = ItemRegistry.All.First(i => Inventory.CategoryOf(i.Id) == InventoryCategory.Tools && i is not StaffItem);
        inventory.Add(tool.Id);
        var toolInstance = inventory.ToolEntries()[0].InstanceId;
        var version = inventory.Equipment.Version;

        Assert.False(inventory.Equipment.TryEquip(0, toolInstance));
        Assert.False(inventory.Equipment.TryEquip(0, 9999));
        Assert.False(inventory.Equipment.TryEquip(-1, toolInstance));
        Assert.Equal(version, inventory.Equipment.Version);
    }

    [Fact]
    public void WornGearFollowsThePoolSoARemovedPieceComesOff()
    {
        var inventory = Inventory.Empty();
        var cap = Own(inventory, GearFor(GearSlot.Head));
        inventory.Equipment.TryEquip((int)GearSlot.Head, cap);

        Assert.True(inventory.RemoveTool(cap));

        Assert.False(inventory.Equipment.IsEquipped(cap));
        Assert.Equal(GearStats.None, inventory.Equipment.Stats);
    }

    [Fact]
    public void APieceIsWornOrOnTheHotbarNeverBoth()
    {
        var inventory = Inventory.Empty();
        var cap = Own(inventory, GearFor(GearSlot.Head));
        Assert.True(inventory.Equipment.TryEquipAuto(cap));

        Assert.True(inventory.EquipTool(0, cap));
        Assert.Equal(cap, inventory.ToolInstanceAt(0));
        Assert.False(inventory.Equipment.IsEquipped(cap));

        // A save keeps it where it is
        var loaded = Inventory.Empty();
        loaded.Import(inventory.Export());
        Assert.Equal(inventory.IdAt(0), loaded.IdAt(0));

        Assert.True(inventory.Equipment.TryEquipAuto(cap));
        Assert.Equal(0, inventory.ToolInstanceAt(0));
        Assert.True(inventory.Equipment.IsEquipped(cap));
    }

    [Fact]
    public void ReplacingAWornPieceKeepsTheOldOneOwned()
    {
        var inventory = Inventory.Empty();
        var first = Own(inventory, GearFor(GearSlot.Head, 0));
        var second = Own(inventory, GearFor(GearSlot.Head, 1));
        inventory.Equipment.TryEquip((int)GearSlot.Head, first);

        inventory.Equipment.TryEquip((int)GearSlot.Head, second);

        Assert.Equal(second, inventory.Equipment.InstanceAt((int)GearSlot.Head));
        Assert.False(inventory.Equipment.IsEquipped(first));
        Assert.Equal(2, inventory.UsedOf(InventoryCategory.Gear));
    }

    [Fact]
    public void EquipmentSurvivesASaveRoundTripAndDropsWhatNoLongerFits()
    {
        var a = Inventory.Empty();
        var cap = Own(a, GearFor(GearSlot.Head));
        var chest = Own(a, GearFor(GearSlot.Chest));
        a.Equipment.TryEquip((int)GearSlot.Head, cap);
        a.Equipment.TryEquip((int)GearSlot.Chest, chest);

        var b = Inventory.Empty();
        b.Import(a.Export());
        Assert.Equal(cap, b.Equipment.InstanceAt((int)GearSlot.Head));
        Assert.Equal(chest, b.Equipment.InstanceAt((int)GearSlot.Chest));
        Assert.Equal(a.Equipment.Stats, b.Equipment.Stats);

        // A save that names the chest piece in the head slot, and a piece it never owned, restores neither
        var data = a.Export();
        data.Equipped = [chest, 9999, 0, 0, 0, 0, 0, 0, 0];
        var c = Inventory.Empty();
        c.Import(data);
        Assert.Equal(0, c.Equipment.InstanceAt(0));
        Assert.Equal(0, c.Equipment.InstanceAt(1));
    }

    [Fact]
    public void GearIntentsRoundTripAndTheServerRulesJudgeThem()
    {
        foreach (var intent in new[] { InventoryIntent.EquipGear(2, 31), InventoryIntent.UnequipGear(6) })
        {
            using var writer = new PacketWriter(NetMessage.InventoryRequest);
            InventoryIntentCodec.Write(writer, intent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.InventoryRequest, reader.Message);
            Assert.Equal(intent, InventoryIntentCodec.Read(reader));
        }

        var inventory = Inventory.Empty();
        var cap = Own(inventory, GearFor(GearSlot.Head));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.EquipGear((int)GearSlot.Chest, cap), false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.EquipGear((int)GearSlot.Head, 4242), false));
        Assert.True(InventoryIntentRules.Apply(inventory, InventoryIntent.EquipGear((int)GearSlot.Head, cap), false));
        Assert.True(inventory.Equipment.IsEquipped(cap));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.UnequipGear((int)GearSlot.Chest), false));
        Assert.True(InventoryIntentRules.Apply(inventory, InventoryIntent.UnequipGear((int)GearSlot.Head), false));
        Assert.False(inventory.Equipment.IsEquipped(cap));
    }
}
