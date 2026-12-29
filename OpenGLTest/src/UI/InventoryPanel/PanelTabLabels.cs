namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// What the [E] panel's tab strip reads: each tab's title and the used/capacity count under it. GL-free; drawn by <c>InventoryPanelRenderer</c>.
/// </summary>
public static class PanelTabLabels
{
    public static string Title(InventoryCategory tab) => tab switch
    {
        InventoryCategory.Blocks => "Blocks",
        InventoryCategory.Tools => "Tools",
        InventoryCategory.Gear => "Gear",
        _ => "Misc",
    };

    public static string Subtitle(Inventory inventory, InventoryCategory tab) =>
        $"{inventory.UsedOf(tab)}/{Inventory.CapacityOf(tab)}";
}
