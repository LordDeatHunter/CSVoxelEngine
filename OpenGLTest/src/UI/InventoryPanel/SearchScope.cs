namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// What a search lists (<see cref="InventorySearch.Search"/>): only items (the inventory list's search,
/// <see cref="InventoryView.SearchHits"/>) or only recipes (the crafting page's, <see cref="InventoryView.RecipeHits"/>).
/// </summary>
public enum SearchScope
{
    /// <summary>Only the owned items (in creative, every item that exists).</summary>
    Items,

    /// <summary>Only the recipes.</summary>
    Recipes,
}
