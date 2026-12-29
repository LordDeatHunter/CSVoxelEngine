using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// GL-free geometry of the [E] panel's side panel, right of the inventory list and as tall: two page buttons
/// (CRAFTING, EQUIPMENT) along its top; on the crafting page the recipe search and the scrolled crafting list
/// (<see cref="Crafting.CraftListLayout"/>); on the equipment page the equipment card and the picked item's preview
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
    public const float ScrollbarBand = 14f;
    public const float MissingToggleWidth = 160f;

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

    /// <summary>The crafting list's viewport: from under the search to the panel's bottom.</summary>
    public static UiRect CraftList(Vector2 screen)
    {
        var inner = Inner(screen);
        var top = SearchBox(screen).Bottom + Gap;
        return UiRect.FromTopLeft(new Vector2(inner.Left, top),
            new Vector2(inner.Size.X - ScrollbarBand, MathF.Max(0f, inner.Bottom - top)));
    }

    /// <summary>The crafting list's scrollbar track, in the band right of the rows.</summary>
    public static UiRect CraftTrack(Vector2 screen)
    {
        var list = CraftList(screen);
        return UiRect.FromTopLeft(new Vector2(list.Right + (ScrollbarBand - UiConfig.ScrollbarWidth) * 0.5f, list.Top),
            new Vector2(UiConfig.ScrollbarWidth, list.Size.Y));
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
