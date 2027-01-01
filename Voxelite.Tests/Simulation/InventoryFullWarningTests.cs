using System.Linq;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The "Inventory full" warning's rule (<see cref="DropManager.BlockedCollectors"/>).</summary>
public sealed class InventoryFullWarningTests
{
    public InventoryFullWarningTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EverythingALootTableDropsFitsAnEmptyInventory()
    {
        // Whatever could not be taken would lie there and warn of a full inventory
        var spilled = ContentRegistry.LootTables.Values
            .SelectMany(table => table.AllEntries().Where(e => !e.IsEmpty && e.NestedName == null)
                .Select(entry => (table.Name, entry.Item)))
            .ToList();
        Assert.NotEmpty(spilled);
        foreach (var (table, item) in spilled)
            Assert.True(Inventory.Empty().CanAccept(item),
                $"loot table '{table}' drops '{SaveNames.NameOf(item)}', which no inventory can hold");
    }
}
