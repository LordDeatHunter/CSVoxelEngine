using System;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>
/// Two-handed items: while one is the selected hotbar item the offhand is disabled, so its item is neither thrown nor lit;
/// selecting a one-handed item gives the offhand back; and an item's <c>hands</c> takes only 1 or 2.
/// </summary>
public sealed class TwoHandedTests
{
    public TwoHandedTests() => TestContent.EnsureLoaded();

    private static ushort TwoHandedId => ContentRegistry.RequireItem("cinder_sword").Id;

    // A torch offhand (it lights) and a throwable flint beside it, a one-handed stone in slot 0 and a two-handed blade in
    // slot 1
    private static Inventory Stocked(ushort offhand)
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.True(inventory.Add(stone, 5, autoEquip: false));
        Assert.True(inventory.Add(offhand, 3, autoEquip: false));
        inventory.EquipStackable(0, stone);
        inventory.EquipStackable(Inventory.OffhandIndex, offhand);
        Assert.True(inventory.Add(TwoHandedId, 1, autoEquip: false));
        var tool = inventory.ToolEntries().LastOrDefault(t => t.ItemId == TwoHandedId);
        if (tool.InstanceId != 0) Assert.True(inventory.EquipTool(1, tool.InstanceId));
        else inventory.EquipStackable(1, TwoHandedId);
        inventory.Select(0);
        return inventory;
    }

    [Fact]
    public void ATwoHandedItemInHandDisablesTheOffhandAndAOneHandedOneGivesItBack()
    {
        var inventory = Stocked(ContentRegistry.RequireBlock("torch").Id);
        Assert.True(inventory.OffhandUsable);
        Assert.True(LanternManager.EmitsFrom(inventory, offhand: true));

        inventory.Select(1);
        Assert.True(inventory.MainHandItem?.TwoHanded);
        Assert.False(inventory.OffhandUsable);
        Assert.False(LanternManager.EmitsFrom(inventory, offhand: true));
        // The offhand still holds its item; only its use is off
        Assert.False(inventory.Offhand.IsEmpty);

        inventory.Select(0);
        Assert.True(inventory.OffhandUsable);
        Assert.True(LanternManager.EmitsFrom(inventory, offhand: true));
    }

    [Fact]
    public void ADisabledOffhandThrowsNothing()
    {
        var inventory = Stocked(ContentRegistry.RequireItem("flint").Id);
        Assert.True(ThrowAction.OffhandThrows(inventory));

        inventory.Select(1);
        Assert.False(ThrowAction.OffhandThrows(inventory));
    }

    [Fact]
    public void HandsTakesOnlyOneOrTwo()
    {
        Assert.False(ItemLoader.ParseHands(null, "test"));
        Assert.False(ItemLoader.ParseHands(1, "test"));
        Assert.True(ItemLoader.ParseHands(2, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseHands(0, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseHands(3, "test"));
    }
}
