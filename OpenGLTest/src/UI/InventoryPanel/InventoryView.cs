using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>Which inventory text field has keyboard focus, if any.</summary>
public enum InventoryFocus
{
    None,

    /// <summary>The inventory list's item search.</summary>
    Search,

    /// <summary>The crafting page's recipe search.</summary>
    RecipeSearch,

    /// <summary>The chest panel's search field.</summary>
    ChestSearch,

    /// <summary>The "how many?" popup (<see cref="InventoryView.Amount"/>): it owns the keyboard while it is up.</summary>
    AmountMenu,
}

/// <summary>
/// Selection state of the [E] inventory panel: which tab the list shows (All or one of <see cref="Filters"/>), which
/// page the side panel shows (<see cref="Page"/>), the two searches, and which list row is picked for preview (a
/// stackable id, or a tool instance). Owned by <see cref="Program"/>; the panel in
/// <see cref="InventoryPanelRenderer"/> only reads it.
/// </summary>
public sealed class InventoryView
{
    /// <summary>The categories the list's tabs select between, after the All tab, in the list's order.</summary>
    public static readonly InventoryCategory[] Filters =
        [InventoryCategory.Blocks, InventoryCategory.Tools, InventoryCategory.Misc, InventoryCategory.Gear];

    public bool IsOpen { get; set; }

    /// <summary>The panel's open and close easing, stepped by the UI pass.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>How many tabs the list's strip has: the All tab (index 0) and one per <see cref="Filters"/> entry.</summary>
    public static readonly int TabCount = Filters.Length + 1;

    // The selected tab: 0 is All, i + 1 is Filters[i]
    private int _tab;

    /// <summary>The side panel's page.</summary>
    public SidePage Page { get; set; } = SidePage.Crafting;

    /// <summary>The inventory list's search field; an empty query shows the filtered list.</summary>
    public SearchFieldState Search { get; } = new();

    /// <summary>The crafting page's recipe search field; an empty query shows every recipe the player may see.</summary>
    public SearchFieldState RecipeSearch { get; } = new();

    /// <summary>Whether tab <paramref name="tab"/> (0 is All, else an index into <see cref="Filters"/> plus one) is the
    /// selected one.</summary>
    public bool IsTabSelected(int tab) => _tab == tab;

    /// <summary>Whether the list shows <paramref name="category"/>: the All tab is selected, or its own tab is.</summary>
    public bool Lists(InventoryCategory category) => _tab == 0 || Filters[_tab - 1] == category;

    /// <summary>The categories the list shows, in <see cref="Filters"/> order.</summary>
    public IReadOnlyList<InventoryCategory> ListedCategories()
    {
        var listed = new List<InventoryCategory>(Filters.Length);
        foreach (var category in Filters)
            if (Lists(category))
                listed.Add(category);
        return listed;
    }

    /// <summary>Selects tab <paramref name="tab"/> (see <see cref="IsTabSelected"/>); the list restarts at its top.</summary>
    public void SelectTab(int tab)
    {
        _tab = tab;
        ScrollOffset = 0f;
        Search.ScrollOffset = 0f;
        Search.Highlight = -1;
    }

    /// <summary>Turns the side panel to <paramref name="page"/>; the equipment page also narrows the list to the gear
    /// category, so the worn slots and the pieces that fill them are shown together.</summary>
    public void ShowPage(SidePage page)
    {
        Page = page;
        if (page == SidePage.Equipment)
            ShowOnly(InventoryCategory.Gear);
    }

    /// <summary>Shows <paramref name="category"/> alone (or every category for null) by selecting its tab.</summary>
    public void ShowOnly(InventoryCategory? category)
    {
        _tab = category is { } c ? Array.IndexOf(Filters, c) + 1 : 0;
        ScrollOffset = 0f;
        Search.ScrollOffset = 0f;
        Search.Highlight = -1;
    }

    /// <summary>This frame's item search results for the field's query, in the categories the list shows; the draw,
    /// the clicks, the keys and the wheel all read the list through here, so they always agree.</summary>
    public IReadOnlyList<SearchHit> SearchHits(Inventory inventory, bool creative)
    {
        var hits = InventorySearch.Search(Search.Query, inventory, creative, SearchScope.Items);
        var listed = new List<SearchHit>(hits.Count);
        foreach (var hit in hits)
            if (Lists(hit.Category))
                listed.Add(hit);
        return listed;
    }

    /// <summary>How the inventory list lays out <paramref name="count"/> entries: in the view the player picked
    /// (<see cref="GameSettings.InventoryGrid"/>).</summary>
    public static ListShape ShapeOf(int count) => new(count, GameSettings.InventoryGrid);

    /// <summary>The recipes the crafting page lists this frame: <see cref="Inventory.ListedRecipes"/>, without the ones the
    /// player lacks materials for while the page hides them (<see cref="GameSettings.HideMissingRecipes"/>). One that only
    /// misses its station stays.</summary>
    public IReadOnlyList<CraftingRecipe> Recipes(Inventory inventory, bool creative)
    {
        var listed = inventory.ListedRecipes(creative);
        return GameSettings.HideMissingRecipes ? listed.Where(inventory.HasMaterials).ToArray() : listed;
    }

    /// <summary>This frame's recipe search results for the recipe field's query, out of the same recipes as
    /// <see cref="Recipes"/>.</summary>
    public IReadOnlyList<SearchHit> RecipeHits(Inventory inventory, bool creative)
    {
        var hits = InventorySearch.Search(RecipeSearch.Query, inventory, creative, SearchScope.Recipes);
        return GameSettings.HideMissingRecipes
            ? hits.Where(hit => hit.Recipe is { } recipe && inventory.HasMaterials(recipe)).ToArray()
            : hits;
    }

    /// <summary>Which text field keys go to; clicking a box focuses it, clicking elsewhere clears it.</summary>
    public InventoryFocus Focus { get; set; }

    /// <summary>Tab in the panel: focuses the next search field on screen (<paramref name="back"/>, with Shift, the one
    /// before), wrapping round. The item search comes first, then the open chest's or the crafting page's own.</summary>
    public void CycleFocus(bool chestOpen, bool back)
    {
        InventoryFocus[] fields = chestOpen ? [InventoryFocus.Search, InventoryFocus.ChestSearch]
            : Page == SidePage.Crafting ? [InventoryFocus.Search, InventoryFocus.RecipeSearch]
            : [InventoryFocus.Search];
        var at = Array.IndexOf(fields, Focus);
        // From no field, Tab enters at the first and Shift+Tab at the last
        if (at < 0) at = back ? 0 : -1;
        Focus = fields[(at + (back ? -1 : 1) + fields.Length) % fields.Length];
    }

    /// <summary>Picked stackable id, or 0 for none.</summary>
    public ushort SelectedId { get; set; }

    /// <summary>Picked tool or gear instance, or 0 for none.</summary>
    public int SelectedToolInstance { get; set; }

    /// <summary>
    /// The crafting page's working state: open recipe, batch size and fed reservations. Survives page switches (so
    /// counts can be checked mid-craft) but is cleared when the panel closes or another recipe is opened.
    /// </summary>
    public CraftingSession Craft { get; } = new();

    /// <summary>The inventory list's eased scroll; the wheel and the track ease it, a thumb drag jumps it.</summary>
    public SmoothScroll Scroll { get; } = new();

    /// <summary>The recipe list's eased scroll; a recipe search scrolls by its field's own.</summary>
    public SmoothScroll RecipeScroll { get; } = new();

    /// <summary>
    /// Canvas pixels the inventory list is drawn scrolled by (<see cref="SmoothScroll.Shown"/>; setting it jumps). The
    /// input handlers clamp on write, and both the draw and the hit-test clamp on read through
    /// <see cref="InventoryPanelLayout.ClampedOffset"/> with that frame's <see cref="ListShape"/>, so the two always agree.
    /// <see cref="InventoryPanelRenderer"/> never writes it.
    /// </summary>
    public float ScrollOffset
    {
        get => Scroll.Shown;
        set => Scroll.JumpTo(value);
    }

    /// <summary>Canvas pixels the recipe list is drawn scrolled by, clamped on read like <see cref="ScrollOffset"/>
    /// (<see cref="SidePanelLayout.ClampedRecipeOffset"/>); setting it jumps.</summary>
    public float RecipeScrollOffset
    {
        get => RecipeScroll.Shown;
        set => RecipeScroll.JumpTo(value);
    }

    /// <summary>Glides every list's scroll toward its target; the UI pass calls it once a frame with its render
    /// time, before anything reads an offset.</summary>
    public void StepScrolls(float timeSeconds)
    {
        Scroll.Step(timeSeconds);
        RecipeScroll.Step(timeSeconds);
        Search.Scroll.Step(timeSeconds);
        RecipeSearch.Scroll.Step(timeSeconds);
    }

    /// <summary>
    /// Canvas pixels the crafting card's content is scrolled by. Both the draw and the hit-test
    /// clamp on read through <see cref="CraftCardLayout.ClampScroll"/> with that frame's layout, so
    /// a card that shrinks below its viewport simply reads as 0. Reset to 0 when another recipe is opened;
    /// <see cref="CraftCardRenderer"/> never writes it.
    /// </summary>
    public float CraftScrollOffset { get; set; }

    /// <summary>
    /// Canvas-Y distance from the scrollbar thumb's top edge to the cursor when the thumb was
    /// grabbed; null while no thumb drag is live.
    /// </summary>
    public float? ThumbDragGrab { get; set; }

    /// <summary>
    /// Row count latched when the thumb was grabbed, so the per-frame drag never re-runs
    /// <see cref="Inventory.StackEntries"/>.
    /// </summary>
    public int ThumbDragRowCount { get; set; }

    /// <summary>A left press on a listed row that may lift into a drag onto a slot; null while none.</summary>
    public RowDrag? Drag { get; set; }

    /// <summary>The "how many?" popup a ctrl-click on a chest or inventory row, or Ctrl+Q, opens over the panel.</summary>
    public AmountMenuView Amount { get; } = new();

    /// <summary>The sparkles behind a lifted <see cref="Drag"/>; they outlive it by their lifetime.</summary>
    public DragTrail Trail { get; } = new();

    /// <summary>The pointer in canvas units, set once a frame before the panel draws; null when there is none.
    /// Read only for hover looks, never for hit-testing a click.</summary>
    public System.Numerics.Vector2? HoverCanvas { get; set; }

    /// <summary>Drops the selection picks; the scroll offsets are kept.</summary>
    public void ClearSelection()
    {
        SelectedId = 0;
        SelectedToolInstance = 0;
    }

    public void EndThumbDrag()
    {
        ThumbDragGrab = null;
    }

    /// <summary>Empties both search fields and drops keyboard focus.</summary>
    public void ClearInput()
    {
        Search.Clear();
        RecipeSearch.Clear();
        Focus = InventoryFocus.None;
    }

    /// <summary>
    /// Returns the panel to its fresh state when a world is opened or closed: the crafting session
    /// must not keep pointing at a dead world's <see cref="Inventory"/>, and no list may carry the
    /// old world's scroll or filters.
    /// </summary>
    public void ResetForNewWorld()
    {
        IsOpen = false;
        Transition.Reset();
        HoverCanvas = null;
        ClearSelection();
        ClearInput();
        Craft.Clear();
        EndThumbDrag();
        ThumbDragRowCount = 0;
        Drag = null;
        CraftScrollOffset = 0f;
        ScrollOffset = 0f;
        RecipeScrollOffset = 0f;
        _tab = 0;
        Page = SidePage.Crafting;
    }
}
