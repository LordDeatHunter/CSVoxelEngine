using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>The fishing tests' content picks, by data flag rather than by name: a rod, two bait kinds and an item that
/// is no bait, and an inventory holding the rod in hand.</summary>
internal static class FishingFixture
{
    public static Item Rod => ItemRegistry.All.First(i => i.Rod != null);

    public static Item[] Baits => ItemRegistry.All.Where(i => i.Bait != null && Inventory.CategoryOf(i.Id) != null)
        .OrderBy(i => i.Id).ToArray();

    public static Item NotBait => ItemRegistry.All.First(i => i.Bait == null && i.Rod == null
        && Inventory.CategoryOf(i.Id) == Inventory.CategoryOf(Baits[0].Id));

    /// <summary>An empty inventory with a new rod in hand.</summary>
    public static Inventory HoldingRod()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Rod.Id));
        var instance = inventory.Tools.Last().InstanceId;
        var slot = Enumerable.Range(0, Inventory.SlotCount).FirstOrDefault(i => inventory.ToolInstanceAt(i) == instance, -1);
        if (slot < 0)
        {
            slot = 0;
            Assert.True(inventory.EquipTool(slot, instance));
        }
        inventory.Select(slot);
        Assert.NotNull(RodBait.HeldRod(inventory));
        return inventory;
    }
}
