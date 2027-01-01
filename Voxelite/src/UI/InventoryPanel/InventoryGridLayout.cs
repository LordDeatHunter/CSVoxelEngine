using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// GL-free geometry of the inventory list's grid view: hotbar-sized cells filling the list's viewport left to right, top
/// to bottom, in canvas units. A cell is only where the list's next entry falls, never a place the player arranges. The
/// columns leave the scrollbar's band free whether or not it shows, so they never move as the list grows; the width left
/// over widens the gaps. <see cref="InventoryPanelLayout"/> picks between this and its rows.
/// </summary>
public static class InventoryGridLayout
{
    private const float CellSize = HotbarLayout.SlotSize;
    private const float MinGap = HotbarLayout.SlotGap;
    // The room between the viewport's edges and the cells
    private const float Pad = 6f;

    /// <summary>How many cells sit side by side.</summary>
    public static int Columns(Vector2 screen) => Math.Max(1, (int)((InnerWidth(screen) + MinGap) / (CellSize + MinGap)));

    /// <summary>The rows of cells <paramref name="count"/> entries fill.</summary>
    public static int Rows(int count, Vector2 screen) => (count + Columns(screen) - 1) / Columns(screen);

    /// <summary>The distance from one cell to the next, across and down.</summary>
    public static float Pitch(Vector2 screen) => CellSize + Gap(screen);

    /// <summary>The scrolled content's height, its padding included.</summary>
    public static float ContentHeight(int count, Vector2 screen) =>
        count == 0 ? 0f : Rows(count, screen) * Pitch(screen) - Gap(screen) + 2f * Pad;

    /// <summary>The cell of entry <paramref name="index"/> in a grid scrolled by <paramref name="offset"/>.</summary>
    public static UiRect CellRect(int index, float offset, Vector2 screen)
    {
        var columns = Columns(screen);
        var pitch = Pitch(screen);
        var spare = InnerWidth(screen) - columns * pitch + Gap(screen);
        return UiRect.FromTopLeft(new Vector2(
            InventoryPanelLayout.RowLeft + Pad + MathF.Floor(spare * 0.5f) + index % columns * pitch,
            InventoryPanelLayout.ListTop + Pad + ScrollList.RowTop(index / columns, offset, pitch)), new Vector2(CellSize));
    }

    /// <summary>The entry whose cell is under a canvas point inside the viewport, if any; the gaps hit nothing.</summary>
    public static int? CellAt(Vector2 point, float offset, int count, Vector2 screen)
    {
        var first = CellRect(0, offset, screen);
        var pitch = Pitch(screen);
        var column = (int)MathF.Floor((point.X - first.Left) / pitch);
        var row = (int)MathF.Floor((point.Y - first.Top) / pitch);
        if (column < 0 || column >= Columns(screen) || row < 0) return null;
        var index = row * Columns(screen) + column;
        return index < count && CellRect(index, offset, screen).Contains(point) ? index : null;
    }

    /// <summary>The entries whose row of cells is at least partly in a viewport <paramref name="view"/> tall, half-open.</summary>
    public static (int First, int EndExclusive) VisibleRange(float offset, int count, float view, Vector2 screen)
    {
        var (first, end) = ScrollList.VisibleRange(offset - Pad, Pitch(screen), Rows(count, screen), view);
        return (first * Columns(screen), Math.Min(count, end * Columns(screen)));
    }

    private static float InnerWidth(Vector2 screen) =>
        InventoryPanelLayout.ScrollbarHitLeft(screen) - InventoryPanelLayout.RowLeft - 2f * Pad;

    private static float Gap(Vector2 screen)
    {
        var columns = Columns(screen);
        return columns == 1 ? MinGap : MathF.Floor((InnerWidth(screen) - columns * CellSize) / (columns - 1));
    }
}
