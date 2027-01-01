using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

public sealed class InventoryTests
{
    public InventoryTests() => TestContent.EnsureLoaded();

    [Fact]
    public void APartialAcquisitionIsKnownBeforeItsGainEventAndRemainsKnownAfterSpending()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        Assert.True(inventory.Add(stone, Inventory.BlockCapacity - 1));
        var knownWhenGained = false;
        var countWhenGained = 0;
        inventory.Gained += id =>
        {
            if (id != dirt) return;
            knownWhenGained = inventory.Knows(id);
            countWhenGained = inventory.CountFor(id);
        };

        Assert.True(inventory.Add(dirt, 5));

        Assert.Equal(1, inventory.CountFor(dirt));
        Assert.True(knownWhenGained);
        Assert.Equal(1, countWhenGained);
        Assert.True(inventory.RemoveAll(dirt));
        Assert.Equal(0, inventory.CountFor(dirt));
        Assert.True(inventory.Knows(dirt));
    }

    [Fact]
    public void BlocksShareOnePoolAcrossIds()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;

        Assert.True(inventory.Add(stone, Inventory.BlockCapacity));
        Assert.Equal(Inventory.BlockCapacity, inventory.UsedOf(InventoryCategory.Blocks));
        Assert.False(inventory.CanAccept(dirt));
        Assert.False(inventory.Add(dirt));
    }

    [Fact]
    public void ToolsAreCappedInstancesThatMorphTogether()
    {
        var inventory = TestInventory.Stocked();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        var filled = ContentRegistry.RequireItem("water_bucket").Id;

        for (var i = inventory.UsedOf(InventoryCategory.Tools); i < Inventory.ToolCapacity; i++)
            Assert.True(inventory.Add(bucket));
        Assert.False(inventory.Add(bucket));

        var first = inventory.ToolEntries()[0].InstanceId;
        inventory.EquipTool(0, first);
        inventory.EquipTool(3, first);
        Assert.True(inventory.MorphTool(first, filled));
        Assert.Equal(filled, inventory.IdAt(0));
        Assert.Equal(filled, inventory.IdAt(3));
    }

    [Fact]
    public void RemovingAToolEmptiesItsSlots()
    {
        var inventory = TestInventory.Stocked();
        var instance = inventory.ToolEntries()[0].InstanceId;
        inventory.EquipTool(0, instance);
        inventory.EquipTool(3, instance);

        Assert.True(inventory.RemoveTool(instance));
        Assert.Equal(0, inventory.IdAt(0));
        Assert.Equal(0, inventory.IdAt(3));
        Assert.False(inventory.ConsumeSelected());
    }

    [Fact]
    public void TheObtainedSetSurvivesASaveRoundTripWithoutTheStack()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        inventory.Add(stone, 1);
        Assert.True(inventory.RemoveAll(stone));
        Assert.Equal(0, inventory.CountFor(stone));

        // Spent but obtained: the saved names bring the id back as known
        var restored = Inventory.Empty();
        restored.Import(inventory.Export());
        Assert.True(restored.Knows(stone));
    }
}
