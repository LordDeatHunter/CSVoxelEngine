using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// A pre-stocked <see cref="Inventory"/> for tests that need blocks and tools to hand. A real
/// player starts from <see cref="Inventory.Empty"/>; this stock exists only in the test project.
/// </summary>
internal static class TestInventory
{
    /// <summary>How many of every placeable block <see cref="Stocked"/> holds: small enough that every block fits in
    /// the shared block pool (<see cref="Inventory.BlockCapacity"/>) with room left for crafted results. Even, since tests spend it in pairs.</summary>
    internal const int StartingStock = 6;

    private const int MaterialStock = 50;

    /// <summary>Tree wood and leaves, and a structure's site-locked blocks, are stocked once, not by
    /// <see cref="StartingStock"/>: every tree species adds two such blocks and every lockable structure a handful, and
    /// the shared block pool must keep room as they grow.</summary>
    private static bool IsStockedOnce(ushort id) =>
        BlockType.IsTreeWood(id) || VoxelEngine.WorldGen.TreeGenerator.LeafById[id] || BlockType.IsSiteLocked(id);

    internal static Inventory Stocked()
    {
        var inventory = Inventory.Empty();
        foreach (var type in BlockType.Types.Values)
        {
            if (!type.HasItem || type.Fluid) continue;
            inventory.Add(type.Id, type.Lantern || IsStockedOnce(type.Id) ? 1 : StartingStock, autoEquip: false);
        }
        // A full pool would silently drop the last blocks and every add a test makes after this
        if (inventory.UsedOf(InventoryCategory.Blocks) >= Inventory.BlockCapacity)
            throw new System.InvalidOperationException(
                $"The stocked blocks fill the block pool ({Inventory.BlockCapacity}); lower {nameof(StartingStock)}.");
        if (ItemRegistry.FindByAction(ItemUseAction.PickupFluid) is { } bucket)
            inventory.Add(bucket.Id, autoEquip: false);
        foreach (var name in new[] { "Copper Pickaxe", "Copper Axe", "Compass", "Obsidian Dagger" })
            if (ItemRegistry.FindByName(name) is { } item)
                inventory.Add(item.Id, autoEquip: false);
        foreach (var name in new[] { "Mud Brick", "Coal", "Crushed Copper" })
            if (ItemRegistry.FindByName(name) is { } item)
                inventory.Add(item.Id, MaterialStock, autoEquip: false);
        return inventory;
    }
}
