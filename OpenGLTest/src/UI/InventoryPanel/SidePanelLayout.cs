using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// GL-free geometry of the [E] panel's side panel, right of the inventory list and as tall: two page buttons
/// (CRAFTING, EQUIPMENT) along its top; on the crafting page the recipe search, the scrolled recipe list and the
/// region the open recipe's craft card fills; on the equipment page the equipment card and the picked item's preview
/// under it. An open chest's card takes the side panel's place. Canvas units.
/// </summary>
public static class SidePanelLayout
{
    public const float WidthMin = 420f;
    public const float WidthMax = 640f;
    public const float Pad = 12f;
    public const float PageButtonHeight = 44f;
    public const float Gap = 8f;
    public const float SearchHeight = InventoryPanelLayout.SearchHeight;
    public const float RowHeight = InventoryPanelLayout.RowHeight;
    public const float ScrollbarBand = 14f;
    public const float MissingToggleWidth = 160f;

    /// <summary>The fewest and most recipe rows the list shows before it scrolls.</summary>
    public const int MinRecipeRows = 3;
    public const int MaxRecipeRows = 10;

    /// <summary>The side panel: right of the inventory list a gap away, level with it and as tall, as wide as the
    /// screen allows between <see cref="WidthMin"/> and <see cref="WidthMax"/>.</summary>
    public static UiRect Panel(Vector2 screen)
    {
        var left = InventoryPanelLayout.PanelLeft + InventoryPanelLayout.PanelWidth(screen) + InventoryPanelLayout.PanelGap;
        var width = Math.Clamp(screen.X - InventoryPanelLayout.PanelRightMargin - left, WidthMin, WidthMax);
        return UiRect.FromTopLeft(new Vector2(left, InventoryPanelLayout.PanelTop),
            new Vector2(width, InventoryPanelLayout.PanelHeight(screen)));
    }

    private static UiRect Inner(Vector2 screen)
    {
        var panel = Panel(screen);
        var rim = PanelFrameLayout.Standard(panel).BorderWidth;
        return UiRect.FromTopLeft(new Vector2(panel.Left + Pad, panel.Top + rim + Pad),
            new Vector2(panel.Size.X - 2f * Pad, panel.Size.Y - rim - 2f * Pad));
    }

    // The page buttons as a tab strip across the top
    private static TabStripLayout PageStrip(Vector2 screen)
    {
        var inner = Inner(screen);
        return new TabStripLayout(UiRect.FromTopLeft(new Vector2(inner.Left, inner.Top),
            new Vector2(inner.Size.X, PageButtonHeight)), Enum.GetValues<SidePage>().Length, Gap);
    }

    /// <summary>Page button <paramref name="page"/>, side by side across the top.</summary>
    public static UiRect PageButton(SidePage page, Vector2 screen) => PageStrip(screen).Tab((int)page);

    /// <summary>The page button under a canvas point, if any.</summary>
    public static SidePage? PageAt(Vector2 point, Vector2 screen) =>
        PageStrip(screen).TabAt(point) is var page and >= 0 ? (SidePage)page : null;

    private static float PageBottom(Vector2 screen) => Inner(screen).Top + PageButtonHeight + Gap;

    /// <summary>The crafting page's recipe search field, left of <see cref="MissingToggle"/>.</summary>
    public static UiRect SearchBox(Vector2 screen)
    {
        var inner = Inner(screen);
        return UiRect.FromTopLeft(new Vector2(inner.Left, PageBottom(screen)),
            new Vector2(inner.Size.X - MissingToggleWidth - Gap, SearchHeight));
    }

    /// <summary>The crafting page's toggle for the recipes the player lacks materials for, right of the search.</summary>
    public static UiRect MissingToggle(Vector2 screen)
    {
        var inner = Inner(screen);
        return UiRect.FromTopLeft(new Vector2(inner.Right - MissingToggleWidth, PageBottom(screen)),
            new Vector2(MissingToggleWidth, SearchHeight));
    }

    /// <summary>The recipe list's viewport: under the search, a share of the page's height in whole rows.</summary>
    public static UiRect RecipeList(Vector2 screen)
    {
        var inner = Inner(screen);
        var top = SearchBox(screen).Bottom + Gap;
        var rows = Math.Clamp((int)((inner.Bottom - top) * 0.45f / RowHeight), MinRecipeRows, MaxRecipeRows);
        return UiRect.FromTopLeft(new Vector2(inner.Left, top), new Vector2(inner.Size.X - ScrollbarBand, rows * RowHeight));
    }

    /// <summary>The recipe list's scrollbar track, in the band right of the rows.</summary>
    public static UiRect RecipeTrack(Vector2 screen)
    {
        var list = RecipeList(screen);
        return UiRect.FromTopLeft(new Vector2(list.Right + (ScrollbarBand - UiConfig.ScrollbarWidth) * 0.5f, list.Top),
            new Vector2(UiConfig.ScrollbarWidth, list.Size.Y));
    }

    public static float ClampedRecipeOffset(float offset, int rowCount, Vector2 screen) =>
        ScrollList.Clamp(offset, rowCount * RowHeight, RecipeList(screen).Size.Y);

    /// <summary>Recipe row <paramref name="row"/>'s rectangle with the list scrolled by <paramref name="offset"/>.</summary>
    public static UiRect RecipeRow(int row, float offset, Vector2 screen)
    {
        var list = RecipeList(screen);
        return UiRect.FromTopLeft(new Vector2(list.Left, list.Top + ScrollList.RowTop(row, offset, RowHeight)),
            new Vector2(list.Size.X, RowHeight));
    }

    /// <summary>The recipe row under a canvas point, if any.</summary>
    public static int? RecipeRowAt(Vector2 point, Vector2 screen, float offset, int rowCount)
    {
        var list = RecipeList(screen);
        if (point.X < list.Left || point.X >= list.Right) return null;
        return ScrollList.RowAt(point.Y - list.Top, offset, RowHeight, rowCount, list.Size.Y);
    }

    /// <summary>Where the open recipe's craft card goes: under the recipe list to the panel's bottom.</summary>
    public static UiRect CardRegion(Vector2 screen)
    {
        var inner = Inner(screen);
        var top = RecipeList(screen).Bottom + Gap + 4f;
        return UiRect.FromTopLeft(new Vector2(inner.Left, top), new Vector2(inner.Size.X, MathF.Max(0f, inner.Bottom - top)));
    }

    /// <summary>The space between the equipment card and the picked item's preview under it.</summary>
    public const float PreviewGap = 32f;

    /// <summary>The equipment page's area under the page buttons, where the equipment card starts.</summary>
    public static UiRect EquipmentRegion(Vector2 screen)
    {
        var inner = Inner(screen);
        var top = PageBottom(screen);
        return UiRect.FromTopLeft(new Vector2(inner.Left, top), new Vector2(inner.Size.X, inner.Bottom - top));
    }
}
