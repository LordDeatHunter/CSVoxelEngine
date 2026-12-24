namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// What the [E] panel's tab strip reads: each tab's title and the count under it. A pool tab reads used/capacity; the
/// crafting page reads how many of the recipes it lists (<see cref="Inventory.ListedRecipes"/>) can be made right now.
/// GL-free; drawn by <c>InventoryPanelRenderer</c>.
/// </summary>
public static class PanelTabLabels
{
    public static string Title(InventoryCategory tab) => tab switch
    {
        InventoryCategory.Blocks => "Blocks",
        InventoryCategory.Tools => "Tools",
        InventoryCategory.Gear => "Gear",
        InventoryCategory.Crafting => "Craft",
        _ => "Misc",
    };

    public static string Subtitle(Inventory inventory, InventoryCategory tab, bool creative)
    {
        if (tab != InventoryCategory.Crafting) return $"{inventory.UsedOf(tab)}/{Inventory.CapacityOf(tab)}";
        return $"{inventory.Craftable().Count}/{inventory.ListedRecipes(creative).Count}";
    }
}
