using System.Linq;
using System.Numerics;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The "Inventory full" warning's rule (<see cref="DropManager.BlockedCollectors"/>): a drop within
/// reach that the pool refuses is reported for that collector, a drop out of reach or one the pool
/// accepts is not, and a goblin's own refusal never counts as the player's. A pool only refuses for want of room: nothing
/// lies about that no inventory could ever hold, and no loot table names such a thing.
/// </summary>
public sealed class InventoryFullWarningTests
{
    public InventoryFullWarningTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    [Fact]
    public void ADropInReachThePoolRefusesIsReported()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 1.5f, 8.5f);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 5f);

        var eye = spot + Vector3.UnitY * DropManager.CollectHeightOffset;
        var collectors = new[] { new DropCollector(eye, _ => false) };
        drops.Update(1f / 60, collectors, chunks);
        Assert.True(drops.PickupBlocked, "a refused drop in reach was not reported");
        Assert.Equal([0], drops.BlockedCollectors);

        // With room again the report clears, and a drop out of reach never reports
        var accepting = new[] { new DropCollector(eye, _ => true) };
        drops.Update(1f / 60, accepting, chunks);
        Assert.False(drops.PickupBlocked);

        var far = new[] { new DropCollector(spot + new Vector3(40f, 0f, 0f), _ => false) };
        drops.Update(1f / 60, far, chunks);
        Assert.False(drops.PickupBlocked);
    }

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

    [Fact]
    public void AThingNoInventoryCouldHoldNeverLiesAbout()
    {
        var moss = ContentRegistry.RequireBlock("hanging_moss").Id;
        Assert.Null(Inventory.CategoryOf(moss));
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 1.5f, 8.5f);

        drops.SpawnAt(moss, spot);
        // One an older save still holds goes the same way
        Assert.False(drops.SpawnRestored(moss, spot, Vector3.Zero, age: 5f));
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void ADropStillHeldBackWarnsOnlyOnceItCouldBeTaken()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 1.5f, 8.5f);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 0f, pickupDelaySeconds: 1f);
        var full = new[] { new DropCollector(spot + Vector3.UnitY * DropManager.CollectHeightOffset, _ => false) };

        drops.Update(0.5f, full, chunks);
        Assert.False(drops.PickupBlocked, "a drop nobody may take yet warned of a full inventory");
        drops.Update(0.6f, full, chunks);
        drops.Update(0.1f, full, chunks);
        Assert.True(drops.PickupBlocked);
    }

    [Fact]
    public void AGoblinsRefusalIsNotThePlayersWarning()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var drops = new DropManager();
        var spot = new Vector3(8.5f, 1.5f, 8.5f);
        drops.SpawnRestored(Stone, spot, Vector3.Zero, age: 5f);

        // The player is far away; a goblin standing on the drop refuses it
        var eye = spot + Vector3.UnitY * DropManager.CollectHeightOffset;
        var collectors = new[]
        {
            new DropCollector(spot + new Vector3(60f, 0f, 0f), _ => true),
            new DropCollector(eye, _ => false),
        };
        drops.Update(1f / 60, collectors, chunks);
        Assert.False(drops.PickupBlocked, "a goblin's refusal warned the player");
        Assert.Equal([1], drops.BlockedCollectors);
    }
}
