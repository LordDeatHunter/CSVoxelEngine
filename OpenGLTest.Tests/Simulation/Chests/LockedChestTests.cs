using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Chests;

/// <summary>
/// Locked chests (<c>chest.lock</c>): the first opening takes exactly one key and is refused, taking nothing, without
/// one; once open the chest stays unlocked for everyone; and a locked chest can never be broken open instead.
/// </summary>
public sealed class LockedChestTests
{
    public LockedChestTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Near = new(4.5f, 5f, 6f);

    private static BlockType LockedChest => BlockType.Types.Values.First(b => b.Chest is { IsLocked: true });

    private static (ChunkManager Manager, ChestManager Chests) World()
    {
        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        center.SetBlockRaw(4, 4, 4, LockedChest.Id, 0);
        return (manager, new ChestManager());
    }

    [Fact]
    public void WithoutAKeyTheChestStaysShutAndNothingIsTaken()
    {
        var (manager, chests) = World();
        var key = LockedChest.Chest!.LockKey;
        var opener = Inventory.Empty();
        var other = ContentRegistry.RequireItem("coal").Id;
        opener.Add(other, 3);

        Assert.True(ChestAccess.IsLocked(chests, manager, 4, 4, 4, out var named));
        Assert.Equal(key, named);
        Assert.Null(ChestAccess.TryOpen(chests, manager, Near, 4, 4, 4, 10f, opener));
        Assert.Null(ChestAccess.TryOpen(chests, manager, Near, 4, 4, 4, 10f));
        Assert.Equal(3, opener.CountFor(other));
        Assert.Null(chests.Peek(4, 4, 4));
    }

    [Fact]
    public void TheFirstOpeningTakesOneKeyAndLeavesItUnlockedForEveryone()
    {
        var (manager, chests) = World();
        var key = LockedChest.Chest!.LockKey;
        var opener = Inventory.Empty();
        opener.Add(key, 2);

        Assert.NotNull(ChestAccess.TryOpen(chests, manager, Near, 4, 4, 4, 10f, opener));
        Assert.Equal(1, opener.CountFor(key));
        Assert.False(ChestAccess.IsLocked(chests, manager, 4, 4, 4, out _));

        // Opening again, by anyone and with no key at all, takes nothing more
        Assert.NotNull(ChestAccess.TryOpen(chests, manager, Near, 4, 4, 4, 10f, opener));
        Assert.NotNull(ChestAccess.TryOpen(chests, manager, Near, 4, 4, 4, 10f, Inventory.Empty()));
        Assert.Equal(1, opener.CountFor(key));
    }

    [Fact]
    public void AnOutOfReachOpenerKeepsItsKey()
    {
        var (manager, chests) = World();
        var key = LockedChest.Chest!.LockKey;
        var opener = Inventory.Empty();
        opener.Add(key, 1);
        Assert.Null(ChestAccess.TryOpen(chests, manager, Near + new Vector3(0, 0, 40), 4, 4, 4, 10f, opener));
        Assert.Equal(1, opener.CountFor(key));
    }

    [Fact]
    public void EveryLockedChestIsUnbreakableAndItsKeyIsAnItem()
    {
        var locked = BlockType.Types.Values.Where(b => b.Chest is { IsLocked: true }).ToList();
        Assert.NotEmpty(locked);
        Assert.All(locked, b =>
        {
            // Breaking a chest spills it, so a breakable locked chest would be a way round its lock
            Assert.True(b.Unbreakable, $"{b.Name} is locked but can be broken open");
            Assert.True(ItemRegistry.IsItem(b.Chest!.LockKey), $"{b.Name}'s key is not an item");
        });
    }
}
