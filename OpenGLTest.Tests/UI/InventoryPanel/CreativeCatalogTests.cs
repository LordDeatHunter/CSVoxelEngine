using System.Linq;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

public sealed class CreativeCatalogTests
{
    public CreativeCatalogTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ACreativeInstanceClearRemovesOnlyThatInstance()
    {
        var inventory = Inventory.Empty();
        var bucket = ContentRegistry.RequireItem("iron_bucket").Id;
        Assert.True(inventory.Add(bucket, 2));
        var instances = inventory.ToolEntries().Select(t => t.InstanceId).ToArray();

        Assert.False(InventoryIntentRules.Apply(inventory,
            InventoryIntent.CreativeClearInstance(instances[0]), creative: false));
        Assert.True(InventoryIntentRules.Apply(inventory,
            InventoryIntent.CreativeClearInstance(instances[0]), creative: true));

        Assert.Equal([instances[1]], inventory.ToolEntries().Select(t => t.InstanceId));
    }
}
