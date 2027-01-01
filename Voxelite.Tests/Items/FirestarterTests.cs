using System.Linq;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Items;

public sealed class FirestarterTests
{
    public FirestarterTests() => TestContent.EnsureLoaded();

    private static ushort Firestarter => ContentRegistry.RequireItem("firestarter").Id;

    [Fact]
    public void DurabilityInstancesAreIndependent()
    {
        var inventory = TestInventory.Stocked();
        Assert.True(inventory.Add(Firestarter));
        Assert.True(inventory.Add(Firestarter));
        var tools = inventory.ToolEntries().Where(t => t.ItemId == Firestarter).ToArray();
        Assert.Equal(2, tools.Length);
        Assert.False(inventory.DamageTool(tools[0].InstanceId, 4));
        Assert.Equal(6, inventory.ToolDurabilityLeft(tools[0].InstanceId));
        Assert.Equal(10, inventory.ToolDurabilityLeft(tools[1].InstanceId));
    }

    [Fact]
    public void ItemStackEntityCarriesComponentsPerInstance()
    {
        var first = new ItemStack(1, Firestarter);
        var second = new ItemStack(2, Firestarter);
        Assert.False(first.Damage(3));
        Assert.Equal(7, first.Get<DurabilityComponent>().UsesLeft);
        Assert.Equal(10, second.Get<DurabilityComponent>().UsesLeft);
        Assert.True(first.CanUseAt(0.0));
        first.MarkUsed(0.0, 1.5f);
        Assert.False(first.CanUseAt(1.0));
        Assert.True(first.CanUseAt(1.5));
        Assert.True(second.CanUseAt(1.0));
    }
}
