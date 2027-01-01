using System;
using System.Numerics;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>What part of the inventory list's scrollbar a point lands on.</summary>
public enum ScrollbarHit
{
    None,
    Thumb,
    TrackAbove,
    TrackBelow,
}

/// <summary>
/// GL-free geometry of the [E] inventory panel's left half — the panel background, the filter
/// chips, the search field with the view switch beside it, the scrolled list (rows, or the cells of
/// <see cref="InventoryGridLayout"/>, as its <see cref="ListShape"/> says) and its scrollbar — in canvas units (see <see cref="UiCanvas"/>).
/// Every method takes the canvas size, mirroring <see cref="SettingsLayout"/>, so the draw in
/// <see cref="InventoryPanelRenderer"/> and the click handling in <c>InventoryPanelInput</c> read one definition.
/// </summary>
public static class InventoryPanelLayout
{
    public const float PanelLeft = 40f;
    public const float PanelTop = 80f;
    /// <summary>The gap to the side panel: both cast frames and their bosses stand in it.</summary>
    public const float PanelGap = 2f * (SkinSheet.FrameOutset + SkinSheet.FrameRoom) - 8f;
    public const float PanelRightMargin = 24f;
    public const float PanelWidthMin = 560f;
    public const float PanelWidthMax = 760f;
    /// <summary>The panel's room inside its frame, which holds the scrollbar at the right.</summary>
    public const float PanelPad = 22f;
    /// <summary>The title row over the filter chips.</summary>
    public const float TitleHeight = 40f;
    public const float FilterHeight = 56f;
    public const float RowHeight = 42f;

    // The search field sits between the filter chips and the list viewport, so the list starts
    // below the field row instead of the chips.
    public const float SearchHeight = 36f;
    public const float SearchGap = 8f;

    /// <summary>Top of the filter chips, under the title.</summary>
    public const float FilterTop = PanelTop + PanelPad + TitleHeight;

    /// <summary>Top of the search field's box, a gap under the filter chips.</summary>
    public const float SearchTop = FilterTop + FilterHeight + SearchGap;

    /// <summary>Top of the row list viewport, under the search field.</summary>
    public const float ListTop = SearchTop + SearchHeight + SearchGap;

    /// <summary>Left edge of the row rectangles (and of their hit area).</summary>
    public const float RowLeft = PanelLeft + PanelPad;

    public const float ScrollbarWidth = 6f;
    /// <summary>Extra hit slack on each side of the thin track, for usability.</summary>
    public const float ScrollbarHitPad = 6f;
    public const float ThumbMinLength = 24f;
    /// <summary>Rows one mouse-wheel notch scrolls by.</summary>
    public const int WheelStepRows = 3;

    // From the panel's box down to the slots: the frame's outer part with its bosses, and a little air
    private const float HotbarGap = SkinSheet.FrameOutset + SkinSheet.FrameRoom + UiTheme.Space.Xs;

    public static float PanelWidth(Vector2 screen) =>
        Math.Clamp((screen.X - PanelLeft - PanelGap - PanelRightMargin) * 0.58f,
            PanelWidthMin, PanelWidthMax);

    /// <summary>Panel height: from <see cref="PanelTop"/> down to a gap above the hotbar.</summary>
    public static float PanelHeight(Vector2 screen) =>
        Math.Max(RowHeight * 2f, HotbarLayout.Top(screen) - HotbarGap - PanelTop);

    /// <summary>The STACK TO NEARBY CHESTS button at the title row's right.</summary>
    /// <summary>The panel's own card, inside its cast frame.</summary>
    public static UiRect Panel(Vector2 screen) =>
        UiRect.FromTopLeft(new Vector2(PanelLeft, PanelTop), new Vector2(PanelWidth(screen), PanelHeight(screen)));

    public static UiRect StackButton(Vector2 screen) =>
        UiRect.FromTopLeft(new Vector2(PanelLeft + PanelWidth(screen) - PanelPad - StackButtonWidth,
            PanelTop + PanelPad + (TitleHeight - StackButtonHeight) * 0.5f - 2f), new Vector2(StackButtonWidth, StackButtonHeight));

    private const float StackButtonWidth = 290f;
    private const float StackButtonHeight = 32f;

    /// <summary>The filter chips as a tab strip: the panel inside its pads, less half a gap at each end so the outer
    /// chips sit as far from the pads as from their neighbors.</summary>
    public static TabStripLayout FilterStrip(Vector2 screen) =>
        new(UiRect.FromTopLeft(new Vector2(PanelLeft + PanelPad + FilterGap * 0.5f, FilterTop),
            new Vector2(PanelWidth(screen) - PanelPad * 2f - FilterGap, FilterHeight)), InventoryView.TabCount, FilterGap);

    /// <summary>
    /// Height of the list viewport. It ends <see cref="PanelPad"/> above the panel's bottom edge,
    /// so a partially visible last row is clipped inside the panel background.
    /// </summary>
    public static float ListHeight(Vector2 screen) =>
        MathF.Max(0f, PanelTop + PanelHeight(screen) - PanelPad - ListTop);

    public static float ContentHeight(ListShape shape, Vector2 screen) =>
        shape.Grid ? InventoryGridLayout.ContentHeight(shape.Count, screen) : shape.Count * RowHeight;

    public static float ClampedOffset(float offset, ListShape shape, Vector2 screen) =>
        ScrollList.Clamp(offset, ContentHeight(shape, screen), ListHeight(screen));

    /// <summary>How far one mouse-wheel notch scrolls: <see cref="WheelStepRows"/> rows, or the two rows of cells about as tall.</summary>
    public static float WheelStep(bool grid, Vector2 screen) =>
        grid ? 2f * InventoryGridLayout.Pitch(screen) : WheelStepRows * RowHeight;

    /// <summary>The entries at least partly in view, half-open.</summary>
    public static (int First, int EndExclusive) VisibleRange(float offset, ListShape shape, Vector2 screen) =>
        shape.Grid
            ? InventoryGridLayout.VisibleRange(offset, shape.Count, ListHeight(screen), screen)
            : ScrollList.VisibleRange(offset, RowHeight, shape.Count, ListHeight(screen));

    /// <summary>The offset that puts entry <paramref name="index"/>'s row at the top of the viewport (not clamped).</summary>
    public static float OffsetAtTop(int index, bool grid, Vector2 screen) =>
        grid ? index / InventoryGridLayout.Columns(screen) * InventoryGridLayout.Pitch(screen) : index * RowHeight;

    /// <summary>The clamped offset nearest <paramref name="offset"/> that shows entry <paramref name="index"/> whole.</summary>
    public static float OffsetToReveal(int index, float offset, ListShape shape, Vector2 screen)
    {
        var (row, height) = shape.Grid
            ? (index / InventoryGridLayout.Columns(screen), InventoryGridLayout.Pitch(screen))
            : (index, RowHeight);
        return ClampedOffset(ScrollList.OffsetToReveal(row, offset, height, ListHeight(screen)), shape, screen);
    }

    public static float RowCenterY(int row, float offset) =>
        ListTop + ScrollList.RowTop(row, offset, RowHeight) + RowHeight * 0.5f;

    /// <summary>Left edge of the search field box.</summary>
    public static float SearchLeft => PanelLeft + PanelPad;

    /// <summary>Width of the search field box: the panel inside its pads, less the view switch.</summary>
    public static float SearchWidth(Vector2 screen) =>
        ViewButton(false, screen).Left - SearchGap - SearchLeft;

    // The gap between the view switch's two buttons
    private const float ViewButtonGap = 4f;

    /// <summary>The view switch's button for the grid or the list: two squares right of the search field, the list's first.</summary>
    public static UiRect ViewButton(bool grid, Vector2 screen) =>
        UiRect.FromTopLeft(new Vector2(PanelLeft + PanelWidth(screen) - PanelPad - SearchHeight
            - (grid ? 0f : SearchHeight + ViewButtonGap), SearchTop), new Vector2(SearchHeight));

    /// <summary>The view (true for the grid) whose button is under a canvas point, if any.</summary>
    public static bool? ViewButtonAt(Vector2 point, Vector2 screen) =>
        ViewButton(true, screen).Contains(point) ? true : ViewButton(false, screen).Contains(point) ? false : null;

    public static (Vector2 Center, Vector2 Size) SearchBoxRect(Vector2 screen) =>
        (new Vector2(SearchLeft + SearchWidth(screen) * 0.5f, SearchTop + SearchHeight * 0.5f),
            new Vector2(SearchWidth(screen), SearchHeight));

    /// <summary>Whether a canvas point is over the search field box.</summary>
    public static bool SearchBoxAt(Vector2 point, Vector2 screen) =>
        InBox(point, SearchBoxRect(screen));

    // The creative catalog row's four action buttons, right-aligned: +1, +10, +100, X.
    public const int CatalogButtonCount = 4;
    public const float CatalogButtonWidth = 38f;
    /// <summary>Drawn and hit-tested height of a catalog button: the row minus a margin, so a
    /// click just above or below the red X lands on the row, not on the clear.</summary>
    public const float CatalogButtonHeight = RowHeight - 12f;
    public const float CatalogButtonGap = 4f;

    /// <summary>What a catalog row's button does; the last one clears the id's counts.</summary>
    public enum CatalogButton
    {
        AddOne,
        AddTen,
        AddHundred,
        Clear,
    }

    /// <summary>Total width of a catalog row's button group.</summary>
    public static float CatalogButtonGroupWidth =>
        CatalogButtonCount * CatalogButtonWidth + (CatalogButtonCount - 1) * CatalogButtonGap;

    /// <summary>Gap between the button group and the row's right edge.</summary>
    public const float CatalogButtonInset = 6f;

    /// <summary>The width a catalog row keeps free at its right for the button group (its
    /// <see cref="Widgets.ListRowLayout.Trailing"/>), so the count ends left of the buttons.</summary>
    public static float CatalogButtonsTrailing => CatalogButtonGroupWidth + CatalogButtonInset;

    /// <summary>Center of a catalog row's button <paramref name="which"/> (0..3), right-aligned.</summary>
    public static Vector2 CatalogButtonCenter(int row, float offset, Vector2 screen, ListShape shape, int which) =>
        new(RowRight(screen, shape) - CatalogButtonInset
            - (CatalogButtonCount - 1 - which) * (CatalogButtonWidth + CatalogButtonGap)
            - CatalogButtonWidth * 0.5f,
            RowCenterY(row, offset));

    /// <summary>
    /// Whether the catalog row naming <paramref name="id"/> (and, for one owned instance, <paramref name="instance"/>,
    /// else 0) shows <paramref name="button"/>. An instance row only removes itself (X); the row of a kind held as
    /// instances only grants new ones (no X, it holds nothing to clear); a stackable row shows all four. The buttons
    /// keep their places either way, so the columns line up.
    /// </summary>
    public static bool ShowsCatalogButton(CatalogButton button, ushort id, int instance) =>
        instance != 0
            ? button == CatalogButton.Clear
            : button != CatalogButton.Clear || !Inventory.IsInstanceKind(id);

    /// <summary>The shown button of the catalog row it names (see <see cref="ShowsCatalogButton"/>) under a canvas
    /// point, if any; a grid's cells have none.</summary>
    public static CatalogButton? CatalogButtonAt(Vector2 point, int row, float offset, ListShape shape, Vector2 screen,
        ushort id, int instance)
    {
        if (shape.Grid) return null;
        for (var which = 0; which < CatalogButtonCount; which++)
        {
            if (!ShowsCatalogButton((CatalogButton)which, id, instance)) continue;
            var center = CatalogButtonCenter(row, offset, screen, shape, which);
            if (MathF.Abs(point.X - center.X) <= CatalogButtonWidth * 0.5f
                && MathF.Abs(point.Y - center.Y) <= CatalogButtonHeight * 0.5f)
                return (CatalogButton)which;
        }
        return null;
    }

    /// <summary>
    /// Right edge of the row hit area: the row rectangle's edge normally, the scrollbar hit band's
    /// left edge while the list overflows, so a point is never both a row and a scrollbar hit.
    /// </summary>
    public static float RowRight(Vector2 screen, ListShape shape) =>
        Overflows(shape, screen)
            ? ScrollbarHitLeft(screen)
            : PanelLeft + PanelWidth(screen) - PanelPad;

    /// <summary>Gap between neighboring filter chips; the draw and the hit-test both leave it out.</summary>
    public const float FilterGap = 6f;

    /// <summary>The drawn (and hit) rectangle of filter chip <paramref name="f"/> (an index into
    /// <see cref="InventoryView.Filters"/> plus one; 0 is the All tab).</summary>
    public static UiRect FilterRect(int f, Vector2 screen) => FilterStrip(screen).Tab(f);

    /// <summary>The filter chip under a canvas point, if any. Matches <see cref="FilterRect"/>, so a gap hits nothing.</summary>
    public static int? FilterAt(Vector2 point, Vector2 screen) =>
        FilterStrip(screen).TabAt(point) is var f and >= 0 ? f : null;

    /// <summary>The entry (a row, or a grid's cell) under a canvas point for a list scrolled by <paramref name="offset"/>, if any.</summary>
    public static int? EntryAt(Vector2 point, Vector2 screen, float offset, ListShape shape)
    {
        if (shape.Grid)
            return IsOverList(point, screen) ? InventoryGridLayout.CellAt(point, offset, shape.Count, screen) : null;
        // Half-open [RowLeft, RowRight): the scrollbar band starts exactly at RowRight while the
        // list overflows, and the edge pixel must belong to one of the two, not both.
        if (point.X < RowLeft || point.X >= RowRight(screen, shape)) return null;
        return ScrollList.RowAt(point.Y - ListTop, offset, RowHeight, shape.Count, ListHeight(screen));
    }

    /// <summary>Whether a canvas point is over the list viewport (the wheel scrolls it there).</summary>
    public static bool IsOverList(Vector2 point, Vector2 screen) =>
        point.X >= PanelLeft && point.X <= PanelLeft + PanelWidth(screen)
        && point.Y >= ListTop && point.Y < ListTop + ListHeight(screen);

    /// <summary>
    /// Whether a canvas point is over the [E] panel's own area: the list panel, or the side panel beside it (crafting or
    /// equipment), frames included. The chest card is judged by its own layout.
    /// </summary>
    public static bool IsOverInventory(Vector2 point, Vector2 screen) =>
        Panel(screen).Inset(-SkinSheet.FrameOutset).Contains(point)
        || SidePanelLayout.Panel(screen).Inset(-SkinSheet.FrameOutset).Contains(point);

    /// <summary>The track runs down the middle of the room between the list and the frame.</summary>
    public static float TrackCenterX(Vector2 screen) =>
        PanelLeft + PanelWidth(screen) - (PanelPad + SkinSheet.FrameInset) * 0.5f;

    public static float ScrollbarHitLeft(Vector2 screen) =>
        TrackCenterX(screen) - ScrollbarWidth * 0.5f - ScrollbarHitPad;

    public static (Vector2 Center, Vector2 Size) TrackRect(Vector2 screen)
    {
        var height = ListHeight(screen);
        return (new Vector2(TrackCenterX(screen), ListTop + height * 0.5f), new Vector2(ScrollbarWidth, height));
    }

    public static (Vector2 Center, Vector2 Size) ThumbRect(Vector2 screen, float offset, ListShape shape)
    {
        var view = ListHeight(screen);
        var (start, length) = ScrollList.Thumb(view, ContentHeight(shape, screen), view, offset, ThumbMinLength);
        return (new Vector2(TrackCenterX(screen), ListTop + start + length * 0.5f),
            new Vector2(ScrollbarWidth, length));
    }

    /// <summary>Scrollbar part under a canvas point; always None while the list fits.</summary>
    public static ScrollbarHit ScrollbarHitAt(Vector2 point, Vector2 screen, float offset, ListShape shape)
    {
        if (!Overflows(shape, screen)) return ScrollbarHit.None;
        var right = TrackCenterX(screen) + ScrollbarWidth * 0.5f + ScrollbarHitPad;
        if (point.X < ScrollbarHitLeft(screen) || point.X > right) return ScrollbarHit.None;
        if (point.Y < ListTop || point.Y > ListTop + ListHeight(screen)) return ScrollbarHit.None;

        var (center, size) = ThumbRect(screen, offset, shape);
        var thumbTop = center.Y - size.Y * 0.5f;
        if (point.Y < thumbTop) return ScrollbarHit.TrackAbove;
        if (point.Y > thumbTop + size.Y) return ScrollbarHit.TrackBelow;
        return ScrollbarHit.Thumb;
    }

    /// <summary>The (clamped) scroll offset that puts the thumb's top edge at canvas Y <paramref name="thumbTop"/>.</summary>
    public static float OffsetForThumbTop(float thumbTop, ListShape shape, Vector2 screen)
    {
        var view = ListHeight(screen);
        return ScrollList.OffsetForThumbStart(thumbTop - ListTop, view, ContentHeight(shape, screen), view, ThumbMinLength);
    }

    private static bool Overflows(ListShape shape, Vector2 screen) =>
        ScrollList.Overflows(ContentHeight(shape, screen), ListHeight(screen));

    private static bool InBox(Vector2 point, (Vector2 Center, Vector2 Size) rect) =>
        MathF.Abs(point.X - rect.Center.X) <= rect.Size.X * 0.5f
        && MathF.Abs(point.Y - rect.Center.Y) <= rect.Size.Y * 0.5f;
}
