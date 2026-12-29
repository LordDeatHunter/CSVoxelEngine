using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Rendering.Overlays.Widgets;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The [E] panel's inventory list: its title, the filter chips (each toggles a category; none on shows them all), the
/// item search and the list or grid switch, the list rows of the categories shown (or the creative catalog's, with their grant buttons) and its
/// scrollbar (as a grid, the same entries through <see cref="InventoryGridRenderer"/>), and the hit-tests that read the same <see cref="InventoryPanelLayout"/>, so a click lands on exactly
/// what was drawn. The side panel beside it is <see cref="SidePanelRenderer"/>; both draw their rows through
/// <see cref="DrawEntryRow"/>. Render thread only.
/// </summary>
internal sealed class InventoryPanelRenderer
{
    // Catalog button labels are smaller than the count font, and shrink further to fit "+100".
    private const float CatalogButtonCapHeight = 12f;

    private const float PanelLeft = InventoryPanelLayout.PanelLeft;
    private const float PanelTop = InventoryPanelLayout.PanelTop;
    private float PanelWidth => InventoryPanelLayout.PanelWidth(_ui.ScreenSize);
    private const float PanelPad = InventoryPanelLayout.PanelPad;
    private const float RowHeight = InventoryPanelLayout.RowHeight;
    internal const float RowIcon = 30f;

    /// <summary>The list well's fill, which a list's edge fades blend toward.</summary>
    internal static readonly Rgba ListWell = Bevels.Inset.FillBottom;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    // The list's pick highlight, cross-fading from the last pick to the new one
    private readonly SelectionFade _pickFade = new();
    private readonly InventoryGridRenderer _grid;
    // The grid's cells in view, refilled every frame
    private readonly List<InventoryGridRenderer.Cell> _cells = [];

    internal InventoryPanelRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _grid = new InventoryGridRenderer(ui);
    }

    /// <summary>
    /// The [E] panel's list: the title with STACK TO NEARBY CHESTS beside it, the filter chips with each category's count, the search field and the list.
    /// The hotbar stays visible underneath so picks can be aimed at slots. The side panel (crafting or equipment) is
    /// drawn by <see cref="SidePanelRenderer"/> unless <paramref name="chestOpen"/>, whose card takes its place.
    /// </summary>
    internal void DrawInventoryPanel(Inventory inventory, InventoryView view, float time,
        float headingDegrees, bool creative, bool chestOpen)
    {
        var screen = _ui.ScreenSize;
        var height = InventoryPanelLayout.PanelHeight(screen);
        // The strip between this panel and the one beside it: the HUD must not peek out between their frames
        var strip = UiRect.FromTopLeft(new Vector2(PanelLeft + PanelWidth, PanelTop),
            new Vector2(InventoryPanelLayout.PanelGap, height));
        _ui.DrawRect(strip.Center, strip.Size, Look.Backdrop);
        _ui.DrawPanelFrame(UiRect.FromTopLeft(new Vector2(PanelLeft, PanelTop), new Vector2(PanelWidth, height)));
        _ui.Bevel.SectionHeader("INVENTORY", PanelLeft + PanelPad + Space.Sm,
            PanelTop + PanelPad + InventoryPanelLayout.TitleHeight * 0.5f, HeaderIcons.Inventory);
        _ui.Bevel.Button(InventoryPanelLayout.StackButton(screen), "STACK TO NEARBY CHESTS", true, SlotBorderColor);

        DrawFilterChips(inventory, view);

        var (searchCenter, searchSize) = InventoryPanelLayout.SearchBoxRect(screen);
        _ui.DrawInputField(searchCenter, searchSize, view.Search.Text, view.Focus == InventoryFocus.Search,
            "Search items", time);
        _ui.IconButtons.DrawChoice(InventoryPanelLayout.ViewButton(false, screen), ButtonIcon.List, !GameSettings.InventoryGrid, "List");
        _ui.IconButtons.DrawChoice(InventoryPanelLayout.ViewButton(true, screen), ButtonIcon.Grid, GameSettings.InventoryGrid, "Grid");

        // A query replaces the list with search results; InventoryPanelInput reads the same InventoryView.SearchHits
        // call, so the drawn rows and the click always agree.
        IReadOnlyList<SearchHit>? hits = view.Search.IsEmpty ? null : view.SearchHits(inventory, creative);

        // One list per frame (never re-query StackEntries/ToolEntries for the visible range: that would double the
        // sort). In creative the list is the whole catalog instead of the player's stock.
        IReadOnlyList<CreativeCatalog.CatalogEntry>? catalog = null;
        IReadOnlyList<InventoryTabs.TabRow>? rows = null;
        int rowCount;
        if (hits != null)
            rowCount = hits.Count;
        else if (creative)
            rowCount = (catalog = CreativeCatalog.Entries(view.ListedCategories(), inventory)).Count;
        else
            rowCount = (rows = InventoryTabs.Entries(inventory, view.ListedCategories())).Count;

        var shape = InventoryView.ShapeOf(rowCount);
        // Clamp the stored offset with this frame's shape, exactly as InventoryPanelInput does
        var offset = InventoryPanelLayout.ClampedOffset(hits != null ? view.Search.ScrollOffset : view.ScrollOffset,
            shape, screen);
        var listHeight = InventoryPanelLayout.ListHeight(screen);
        var list = UiRect.FromTopLeft(new Vector2(InventoryPanelLayout.RowLeft, InventoryPanelLayout.ListTop),
            new Vector2(PanelWidth - 2f * PanelPad, listHeight));
        _ui.Bevel.Inset(list);
        var (first, end) = InventoryPanelLayout.VisibleRange(offset, shape, screen);
        _pickFade.Step(SelectionFade.KeyOf(view.SelectedId, view.SelectedToolInstance), time);

        // A glClear honors the scissor, so the pass's one full-screen depth clear must happen before the scissor goes
        // on; otherwise the icons would z-fight the world's depth. Nothing but the row loops may run while it is
        // enabled, and nothing may return from inside this block.
        _ui.EnsureDepthCleared();
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + _ui.OverlayOffset, list.Size,
            _ui.Scale, _ui.WindowSize, _ui.FramebufferSize);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            if (shape.Grid)
            {
                _cells.Clear();
                for (var i = first; i < end; i++)
                    _cells.Add(hits != null ? HitCell(i, offset, hits[i], view, inventory, creative)
                        : catalog != null ? CatalogCell(i, offset, catalog[i], view, inventory)
                        : RowCell(i, offset, rows![i], view, inventory));
                _grid.Draw(_cells, _ui.Pointer is { } pointer ? InventoryPanelLayout.EntryAt(pointer, screen, offset, shape) : null,
                    inventory, headingDegrees, time);
            }
            else if (hits != null)
            {
                // In creative an item hit is a catalog row, with the same grant buttons as the list's
                for (var i = first; i < end; i++)
                {
                    var highlighted = i == view.Search.Highlight;
                    if (creative)
                        DrawCatalogRow(i, offset, shape, inventory, hits[i].Id, hits[i].Name, hits[i].Count,
                            hits[i].ToolInstance, highlighted, headingDegrees, time, null);
                    else
                        DrawItemHit(i, offset, shape, inventory, hits[i], highlighted, headingDegrees, time);
                }
            }
            else if (catalog != null)
            {
                for (var i = first; i < end; i++)
                    DrawCatalogRow(i, offset, shape, inventory, catalog[i].Id, catalog[i].Name, catalog[i].Count,
                        catalog[i].InstanceId,
                        catalog[i].InstanceId != 0 && view.SelectedToolInstance == catalog[i].InstanceId,
                        headingDegrees, time,
                        catalog[i].InstanceId != 0 ? _pickFade.Amount(catalog[i].InstanceId, time) : null);
            }
            else if (rows != null)
            {
                for (var i = first; i < end; i++)
                {
                    var row = rows[i];
                    var mark = EquippedMark.Of(inventory, row.Id, row.InstanceId);
                    // An instance row is picked by its instance and shows its own wear; a stack is picked by its id
                    var instance = row.InstanceId != 0;
                    DrawEntryRow(ItemRow(i, offset, shape), list, i, row.Id, row.Name,
                        instance ? mark.CountLabel("1") : row.Count.ToString(),
                        instance ? view.SelectedToolInstance == row.InstanceId : view.SelectedId == row.Id, false,
                        headingDegrees, time, RowRarity(inventory, row.Id, row.InstanceId), mark.Accent,
                        instance ? inventory.ToolDurabilityFraction(row.InstanceId) : null, hotbarSlot: mark.HotbarSlot,
                        pick: _pickFade.Amount(SelectionFade.KeyOf(row.Id, row.InstanceId), time),
                        ammo: AmmoOf(inventory, row.Id), orbFill: OrbFillIconRenderer.FillOf(inventory, row.InstanceId),
                        look: FluidLayer.FrameOf(inventory.GetToolStack(row.InstanceId)));
                }
            }
            if (rowCount == 0)
                using (_ui.UseFont(UiFont.Body))
                    _ui.DrawTextMiddle(hits != null ? "Nothing matches" : "Nothing here yet", list.Center,
                        _ui.CountScale, TextDim);
        }
        finally
        {
            _gl.Disable(EnableCap.ScissorTest);
        }

        // The scrollbar sits in the panel's right padding and only exists while the list overflows
        var (trackCenter, trackSize) = InventoryPanelLayout.TrackRect(screen);
        _ui.Bevel.Scroll(list, new UiRect(trackCenter, trackSize), InventoryPanelLayout.ContentHeight(shape, screen),
            listHeight, offset, ListWell);

        if (!chestOpen)
            _ui.Side.Draw(inventory, view, time, headingDegrees, creative);
        _ui.IconButtons.DrawTooltip(time);
    }

    // A grid cell of a search hit: the keyboard's highlight is its pick, as on the hit's row
    private InventoryGridRenderer.Cell HitCell(int index, float offset, SearchHit hit, InventoryView view, Inventory inventory,
        bool creative) =>
        new(index, InventoryGridLayout.CellRect(index, offset, _ui.ScreenSize).Center, hit.Id, hit.Count, hit.ToolInstance,
            creative ? CatalogMark(inventory, hit.Id, hit.ToolInstance) : EquippedMark.Of(inventory, hit.Id, hit.ToolInstance),
            index == view.Search.Highlight);

    // A grid cell of the creative catalog; like its row, only an owned instance shows the pick
    private InventoryGridRenderer.Cell CatalogCell(int index, float offset, CreativeCatalog.CatalogEntry entry, InventoryView view,
        Inventory inventory) =>
        new(index, InventoryGridLayout.CellRect(index, offset, _ui.ScreenSize).Center, entry.Id, entry.Count, entry.InstanceId, CatalogMark(inventory, entry.Id, entry.InstanceId),
            entry.InstanceId != 0 && view.SelectedToolInstance == entry.InstanceId);

    private InventoryGridRenderer.Cell RowCell(int index, float offset, InventoryTabs.TabRow row, InventoryView view, Inventory inventory) =>
        new(index, InventoryGridLayout.CellRect(index, offset, _ui.ScreenSize).Center, row.Id, row.Count, row.InstanceId, EquippedMark.Of(inventory, row.Id, row.InstanceId),
            row.InstanceId != 0 ? view.SelectedToolInstance == row.InstanceId : view.SelectedId == row.Id);

    // The list's tab strip: All, then each category's name and its used/capacity count, the selected one on a polished plate
    private void DrawFilterChips(Inventory inventory, InventoryView view)
    {
        var screen = _ui.ScreenSize;
        for (var f = 0; f < InventoryView.TabCount; f++)
        {
            var rect = InventoryPanelLayout.FilterRect(f, screen);
            var on = view.IsTabSelected(f);
            var name = f == 0 ? "ALL" : PanelTabLabels.Title(InventoryView.Filters[f - 1]).ToUpperInvariant();
            _ui.Bevel.Tab(rect, "", on);
            var title = _ui.FitLine(name, _ui.CountScale, rect.Size.X - 8f);
            _ui.DrawTextMiddle(title.Text, rect.Center - new Vector2(0f, 10f), title.Scale, on ? PlateInk : Paint);
            using var _ = _ui.UseFont(UiFont.Body);
            var subtitle = f == 0 ? AllCount(inventory) : PanelTabLabels.Subtitle(inventory, InventoryView.Filters[f - 1]);
            var count = _ui.FitLine(subtitle, _ui.CountScale,
                rect.Size.X - 8f);
            _ui.DrawTextMiddle(count.Text, rect.Center + new Vector2(0f, 12f), count.Scale, on ? PlateInk : TextDim);
        }
    }

    // The All tab's count: everything held, across the pools the other tabs show
    private static string AllCount(Inventory inventory)
    {
        var used = 0;
        foreach (var category in InventoryView.Filters)
            used += inventory.UsedOf(category);
        return used.ToString();
    }

    // An item list row's rectangle: the row's own band, short of the scrollbar band while the list overflows
    private UiRect ItemRow(int row, float offset, ListShape shape)
    {
        var right = InventoryPanelLayout.RowRight(_ui.ScreenSize, shape);
        return new UiRect(new Vector2((InventoryPanelLayout.RowLeft + right) * 0.5f, InventoryPanelLayout.RowCenterY(row, offset)),
            new Vector2(right - InventoryPanelLayout.RowLeft, RowHeight - 4f));
    }

    /// <summary>
    /// A row being dragged (<see cref="RowDrag"/>): its item rides the pointer over everything drawn so far, the
    /// rows, the cards and the hotbar it is aimed at.
    /// </summary>
    internal void DrawDraggedRow(ushort id, Vector2 pointer, float headingDegrees, float timeSeconds)
    {
        _ui.ClearDepthForOverlay();
        _ui.DrawIdIcon(pointer, RowIcon * 1.4f, id, headingDegrees, timeSeconds);
    }

    /// <summary>The sparkles <see cref="DragTrail"/> leaves behind a dragged row, drawn under the dragged icon.</summary>
    internal void DrawDragTrail(DragTrail trail)
    {
        if (trail.Count == 0) return;
        _ui.ClearDepthForOverlay();
        for (var i = 0; i < trail.Count; i++)
        {
            var particle = trail.At(i);
            var left = DragTrail.Remaining(particle);
            var size = HudConfig.DragTrailSizePixels * (0.4f + 0.6f * left);
            _ui.DrawSquare(particle.Position, size, new Rgba(255, 236, 160, (byte)(HudConfig.DragTrailAlpha * left)));
        }
    }

    /// <summary>The filter chip under a window-pixel point, if any.</summary>
    internal int? FilterAt(Vector2 point) => InventoryPanelLayout.FilterAt(_ui.ToCanvas(point), _ui.ScreenSize);

    /// <summary>
    /// Index of the list's entry (its row or grid cell) under a window-pixel point for a list of this shape, scrolled by
    /// <paramref name="scrollOffset"/> canvas pixels, if any. Only the drawn rectangle hits; the
    /// panel's right padding is reserved for the scrollbar.
    /// </summary>
    internal int? PanelEntryAt(Vector2 point, float scrollOffset, ListShape shape) =>
        InventoryPanelLayout.EntryAt(_ui.ToCanvas(point), _ui.ScreenSize, scrollOffset, shape);

    /// <summary>Whether a window-pixel point is over the panel's search field box.</summary>
    internal bool SearchBoxAt(Vector2 windowPoint) =>
        InventoryPanelLayout.SearchBoxAt(_ui.ToCanvas(windowPoint), _ui.ScreenSize);

    // The rarity a row shows: a tool or gear row's own rolled stack, else its item's.
    internal static Rarity RowRarity(Inventory inventory, ushort id, int toolInstance) =>
        Rarities.Of(id, toolInstance != 0 ? inventory.GetToolStack(toolInstance) : null);

    /// <summary>
    /// One list row in <paramref name="row"/> (hovered only while the pointer is also inside <paramref name="list"/>,
    /// the clip): the fill, the rarity chrome, the status accent bar, the icon (with its hotbar key chip), the name in the
    /// body font cut to the room the count leaves, the count and, for a worn instance, its durability bar.
    /// <paramref name="pick"/> is how strongly it shows the pick highlight while a pick cross-fades
    /// (<see cref="SelectionFade"/>); without one the highlight follows <paramref name="selected"/> at once.
    /// </summary>
    internal void DrawEntryRow(UiRect row, UiRect list, int index, ushort id, string name, string count, bool selected,
        bool dim, float headingDegrees, float timeSeconds, Rarity rarity, Rgba? accent = null, float? durability = null,
        float trailing = 0f, int hotbarSlot = -1, float? pick = null, int? ammo = null, OrbFillComponent? orbFill = null, int look = 0)
    {
        var layout = new ListRowLayout(row, RowIcon, trailing);
        var picked = pick ?? (selected ? 1f : 0f);
        var hovered = picked < 1f && _ui.Pointer is { } pointer && row.Contains(pointer) && list.Contains(pointer);
        DrawRowFill(row, hovered, picked);
        var style = RarityStyle.Of(rarity);
        _ui.Chrome.DrawRow(row.Center, row.Size, style, timeSeconds, index, dim ? RarityStyleConfig.DimOpacity : 1f);

        // The accent bar drawn over the chrome stays the row's status (equipped, ready, a recipe hit); the rarity
        // shows through the chrome and the name color (Uncommon's green equals the ready green).
        if ((accent ?? (selected ? Look.RowEdge : null)) is { } barColor)
            _ui.DrawRect(layout.Accent.Center, layout.Accent.Size, dim ? TextDim : barColor);

        _ui.DrawIdIcon(layout.Icon.Center, RowIcon, id, headingDegrees, timeSeconds, look: look);
        _ui.OrbFills.Draw(layout.Icon.Center, RowIcon, id, orbFill);
        if (hotbarSlot >= 0)
            DrawHotbarChip(layout.HotbarChip, hotbarSlot);

        if (ammo is { } shots)
        {
            var text = shots.ToString();
            var size = _ui.Font!.MeasureSize(text.AsSpan(), _ui.CountScale);
            _ui.DrawText(text, layout.Icon.Center + layout.Icon.Size * 0.5f - size, _ui.CountScale,
                shots > 0 ? ItemSlotRenderer.AmmoColor : ItemSlotRenderer.AmmoEmptyColor);
        }

        var countWidth = count.Length == 0 ? 0f : _ui.TextWidth(count, _ui.CountScale);
        _ui.DrawTextCenteredY(count, layout.CountLeft(countWidth), row.Center.Y, _ui.CountScale,
            dim && !selected ? TextDim : Rgba.White);

        using var _ = _ui.UseFont(UiFont.Body);
        _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, layout.NameWidth(countWidth)), layout.NameLeft,
            layout.NameCenterY(durability != null), _ui.CountScale, dim && !selected ? TextDim : style.Color);

        if (durability == null) return;
        _ui.DrawDurabilityBar(layout.SublineCenter, ListRowLayout.SublineWidth, durability.Value);
    }

    /// <summary>A row lies bare on the well, a thin rule under it. Under the pointer or picked it fills, with a bright line
    /// along its top, and it darkens while held.</summary>
    internal void DrawRowFill(UiRect row, bool hovered, float picked)
    {
        _ui.DrawRect(new Vector2(row.Center.X, row.Bottom + RuleDrop), new Vector2(row.Size.X - 2f * Space.Sm, Border.Standard),
            RowRule);
        var hover = _ui.Bevel.HoverEase(row, hovered);
        var lit = MathF.Max(hover, picked);
        if (lit <= 0f) return;
        var pressed = WidgetStates.Of(enabled: true, hovered, _ui.PointerDown) == WidgetState.Pressed;
        var fill = Rgba.Lerp(pressed ? PressedBackground : HoverBackground, Look.RowPicked, picked);
        _ui.DrawRect(row.Center, row.Size, fill.WithAlpha(lit));
        _ui.DrawRect(new Vector2(row.Center.X, row.Top + Border.Standard * 0.5f), new Vector2(row.Size.X, Border.Standard),
            Look.RowEdge.WithAlpha(lit));
    }

    // How far under a row's rectangle the rule to the next one runs: the middle of the gap between them
    private const float RuleDrop = 2f;

    // An owned item hit wears the same equipped marks as the list's own rows
    private void DrawItemHit(int row, float offset, ListShape shape, Inventory inventory, SearchHit hit, bool selected,
        float headingDegrees, float timeSeconds)
    {
        var mark = EquippedMark.Of(inventory, hit.Id, hit.ToolInstance);
        DrawEntryRow(ItemRow(row, offset, shape), ListClip(), row, hit.Id, hit.Name,
            mark.CountLabel(hit.ToolInstance != 0 ? "1" : hit.Count.ToString()), selected, false, headingDegrees,
            timeSeconds, RowRarity(inventory, hit.Id, hit.ToolInstance), mark.Accent, hotbarSlot: mark.HotbarSlot,
            ammo: AmmoOf(inventory, hit.Id), orbFill: OrbFillIconRenderer.FillOf(inventory, hit.ToolInstance),
            look: FluidLayer.FrameOf(inventory.GetToolStack(hit.ToolInstance)));
    }

    // The shots a bow row's item has in the inventory (see BowShot.AmmoCount), null for anything that is no bow
    internal static int? AmmoOf(Inventory inventory, ushort id) =>
        ItemRegistry.TryGet(id)?.Bow is { } bow ? BowShot.AmmoCount(bow, inventory) : null;

    private UiRect ListClip() => UiRect.FromTopLeft(new Vector2(InventoryPanelLayout.RowLeft, InventoryPanelLayout.ListTop),
        new Vector2(PanelWidth - 2f * PanelPad, InventoryPanelLayout.ListHeight(_ui.ScreenSize)));

    // A creative catalog row: a kind (granted by its + buttons, cleared by its X unless it is held as instances) or one
    // owned instance of a tool or gear kind (its own wear and marks, removed by its X)
    private void DrawCatalogRow(int row, float offset, ListShape shape, Inventory inventory, ushort id, string name, int count,
        int instance, bool selected, float headingDegrees, float timeSeconds, float? pick)
    {
        var mark = CatalogMark(inventory, id, instance);
        DrawEntryRow(ItemRow(row, offset, shape), ListClip(), row, id, name, mark.CountLabel(count.ToString()), selected,
            false, headingDegrees, timeSeconds, RowRarity(inventory, id, instance), mark.Accent,
            instance != 0 ? inventory.ToolDurabilityFraction(instance) : null,
            InventoryPanelLayout.CatalogButtonsTrailing, mark.HotbarSlot, pick,
            look: FluidLayer.FrameOf(inventory.GetToolStack(instance)));
        for (var which = 0; which < InventoryPanelLayout.CatalogButtonCount; which++)
        {
            if (!InventoryPanelLayout.ShowsCatalogButton((InventoryPanelLayout.CatalogButton)which, id, instance)) continue;
            var center = InventoryPanelLayout.CatalogButtonCenter(row, offset, _ui.ScreenSize, shape, which);
            var label = (InventoryPanelLayout.CatalogButton)which switch
            {
                InventoryPanelLayout.CatalogButton.AddOne => "+1",
                InventoryPanelLayout.CatalogButton.AddTen => "+10",
                InventoryPanelLayout.CatalogButton.AddHundred => "+100",
                _ => "X",
            };
            var danger = (InventoryPanelLayout.CatalogButton)which == InventoryPanelLayout.CatalogButton.Clear;
            DrawCatalogButton(center, label, danger);
        }
    }

    // The kind's own entry of a tool or gear holds nothing, so only its instances wear the equipped marks
    private static EquippedMark CatalogMark(Inventory inventory, ushort id, int instance) =>
        instance == 0 && Inventory.IsInstanceKind(id) ? new EquippedMark(-1, false) : EquippedMark.Of(inventory, id, instance);

    private void DrawCatalogButton(Vector2 center, string label, bool danger)
    {
        var face = _ui.Bevel.InlineButton(new UiRect(center,
            new Vector2(InventoryPanelLayout.CatalogButtonWidth, InventoryPanelLayout.CatalogButtonHeight)),
            danger ? DangerRed : AccentAmber);
        if (_ui.Font == null) return;

        // Cap-sized, then shrunk to fit the button's inner width so "+100" never spills into its neighbor
        var scale = _ui.Font.ScaleForCapHeight(CatalogButtonCapHeight);
        var maxWidth = InventoryPanelLayout.CatalogButtonWidth - 8f;
        var width = _ui.Font.MeasureSize(label.AsSpan(), scale).X;
        if (width > maxWidth)
            scale *= maxWidth / width;
        _ui.DrawTextMiddle(label, face.Center, scale, danger ? DangerRed : Rgba.White);
    }

    // The hotbar key ("1".."9", "0") of the slot showing a row's item, on a chip over the icon's top-left corner
    private void DrawHotbarChip(UiRect chip, int slot)
    {
        _ui.DrawRect(chip.Center, chip.Size, ChipBackground);
        _ui.DrawBorder(chip.Center, chip.Size, Border.Thin, ReadyGreen);
        _ui.DrawTextMiddle(EquippedMark.HotbarKey(slot), chip.Center, _ui.CapHeightScale(11f), Rgba.White);
    }
}
