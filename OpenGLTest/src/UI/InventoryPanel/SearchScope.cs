namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// What the [E] panel's search lists (<see cref="InventorySearch.Search"/>): only items, or only recipes. The open
/// tab decides (<see cref="InventoryView.SearchScope"/>): the Craft tab searches recipes, every other tab items.
/// </summary>
public enum SearchScope
{
    /// <summary>Only the owned items (in creative, every item that exists).</summary>
    Items,

    /// <summary>Only the recipes.</summary>
    Recipes,
}
