using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.App;
using VoxelEngine.Content;
using VoxelEngine.Content.Quests;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.Entities;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>
/// DevStudio's left panel: the section picker (a drop-down over the panel's whole width, so every section's full name is
/// readable, there is room for more of them and the viewport loses nothing), the search field, a row of chips where the
/// section has some (the two machine tabs; the quest page draws its own kind filters there), and the section's list. Items
/// and quest icons are a grid of icon slots, machines and entities rows with the block's icon or the entity's portrait
/// before the name, trees and statues two columns of names. Icons offer their hover tooltip. Laid out on every
/// <see cref="Draw"/>, which is what <see cref="Press"/> then hits.
/// </summary>
internal sealed class SectionPanel
{
    private const float SlotSize = 48f;
    // A species and a statue have no icon, so their slots are wide enough to hold the name
    private const int NameColumns = 2;
    private const float NameRowH = 30f;
    private const float IconRowH = 36f;
    private const float Left = DevStudioUi.Pad + DevStudioUi.Inner;

    private static readonly MachineGroup[] Groups = Enum.GetValues<MachineGroup>();

    private readonly StudioSections _sections;
    private readonly EntityPortraits _portraits;
    private readonly StudioTooltip _tooltip;
    private readonly Action<int> _picked;
    // One option per StudioTab, in its order
    private readonly DropdownState _picker;
    private readonly Dictionary<(StudioTab, MachineGroup), StudioGrid> _grids = new();
    private readonly List<(UiRect Rect, MachineGroup Group)> _groupChips = [];
    // The list the search field holds the query of
    private (StudioTab, MachineGroup)? _searched;

    /// <param name="picked">Told the entry a pressed slot shows.</param>
    internal SectionPanel(StudioSections sections, TextFieldKeys keys, EntityPortraits portraits, StudioTooltip tooltip,
        Action<int> picked)
    {
        _sections = sections;
        _portraits = portraits;
        _tooltip = tooltip;
        _picked = picked;
        _picker = new DropdownState(Array.ConvertAll(Enum.GetNames<StudioTab>(), name => name.ToUpperInvariant()))
        {
            Box = Row(DevStudioUi.Pad + DevStudioUi.Inner, DevStudioUi.ChipH),
        };
        Search = new SearchField(keys, query =>
        {
            sections.SetQuery(query);
            Grid.ScrollToTop();
        });
    }

    internal SearchField Search { get; }

    /// <summary>The open list's slots, each list with its own scroll position.</summary>
    internal StudioGrid Grid
    {
        get
        {
            if (!_grids.TryGetValue(ShownList, out var grid)) _grids[ShownList] = grid = new StudioGrid();
            return grid;
        }
    }

    private (StudioTab, MachineGroup) ShownList =>
        (_sections.Tab, _sections.Tab == StudioTab.Machines ? _sections.Machines.Group : default);

    /// <summary>Drops the section list down, as a click on it does.</summary>
    internal void OpenPicker()
    {
        if (!_picker.IsOpen) _picker.Click(_picker.Box.Center, out _);
    }

    /// <summary>A left press: the section list first, since it covers what is under it. True when the panel used
    /// it.</summary>
    internal bool Press(Vector2 point)
    {
        switch (_picker.Click(point, out var chosen))
        {
            case DropdownClick.Chosen:
                Search.Blur();
                _sections.Tab = (StudioTab)chosen;
                return true;
            case DropdownClick.Toggled or DropdownClick.Dismissed:
                Search.Blur();
                return true;
        }
        if (Search.Press(point)) return true;
        foreach (var (rect, group) in _groupChips)
        {
            if (!rect.Contains(point)) continue;
            _sections.Machines.Show(group);
            return true;
        }
        if (Grid.EntryAt(point) is not { } entry) return false;
        _picked(entry);
        return true;
    }

    /// <summary>Lays the panel out and draws it, but for what lies over the finished frame
    /// (<see cref="DrawOverlay"/>).</summary>
    /// <param name="questIcon">The quest whose icon the QUESTS grid highlights.</param>
    internal void Draw(UIRenderer ui, QuestType? questIcon, float time)
    {
        var tab = _sections.Tab;
        var bottom = ui.ScreenSize.Y - DevStudioUi.Pad;
        // Over the quest canvas nothing may show through a panel
        ui.DrawPanelFrame(UiRect.FromTopLeft(new Vector2(DevStudioUi.Pad),
            new Vector2(DevStudioUi.PanelWidth, bottom - DevStudioUi.Pad)), tab == StudioTab.Quests);

        if (_searched != ShownList)
        {
            _searched = ShownList;
            Search.Show(_sections.Query);
        }
        var y = DevStudioUi.GridHeaderTop;
        Search.Box = Row(y, SearchField.Height);
        Search.Draw(ui, _sections.VisibleCount, time);
        y += SearchField.Height;
        _groupChips.Clear();
        if (tab == StudioTab.Machines) DrawGroupChips(ui, y + Space.Xs);
        if (tab is StudioTab.Machines or StudioTab.Quests) y += Space.Xs + DevStudioUi.ChipH;
        y += Space.Sm;

        DrawList(ui, Row(y, bottom - DevStudioUi.Inner - y), questIcon);
        Grid.DrawScrollbar(ui);
        if (_sections.VisibleCount == 0)
            StudioWidgets.Caption(ui, "no matches", Left, y + NameRowH * 0.5f, DevStudioUi.ContentWidth);
    }

    /// <summary>Draws the section picker, whose open list covers the panel, and the hovered icon's tooltip over the finished
    /// frame.</summary>
    /// <param name="covered">Whether something else lies over the icons, so none shows its tooltip.</param>
    internal void DrawOverlay(UIRenderer ui, float time, bool covered)
    {
        if (covered || _picker.IsOpen) _tooltip.Clear();
        ui.ClearDepthForOverlay();
        using (ui.UseFont(UiFont.Body))
            DropdownRenderer.Draw(ui, _picker, (int)_sections.Tab, ui.Pointer, ui.CountScale);
        _tooltip.Draw(ui, time);
    }

    private void DrawGroupChips(UIRenderer ui, float top)
    {
        var strip = new TabStripLayout(Row(top, DevStudioUi.ChipH), Groups.Length, Space.Xs);
        for (var i = 0; i < Groups.Length; i++)
        {
            _groupChips.Add((strip.Tab(i), Groups[i]));
            StudioWidgets.Chip(ui, strip.Tab(i), Groups[i].ToString().ToUpperInvariant(), _sections.Machines.Group == Groups[i]);
        }
    }

    private void DrawList(UIRenderer ui, UiRect view, QuestType? questIcon)
    {
        switch (_sections.Tab)
        {
            case StudioTab.Items:
                Grid.LayoutSquares(view, SlotSize, _sections.VisibleCount, _sections.Visible);
                DrawItems(ui);
                break;
            case StudioTab.Entities:
                Grid.LayoutRows(view, 1, IconRowH, _sections.VisibleCount, _sections.Visible);
                DrawIconRows(ui, i => _sections.Entities.Entries[i].DisplayName,
                    (slot, i) => DrawPortrait(ui, slot, _sections.Entities.Entries[i].Name));
                break;
            case StudioTab.Machines:
                Grid.LayoutRows(view, 1, IconRowH, _sections.VisibleCount, _sections.Visible);
                var blocks = _sections.Machines.Shown.Entries;
                DrawIconRows(ui, i => blocks[i].DisplayName, (slot, i) => DrawBlock(ui, slot, blocks[i].Id));
                break;
            case StudioTab.Trees:
                Grid.LayoutRows(view, NameColumns, NameRowH, _sections.VisibleCount, _sections.Visible);
                DrawNames(ui, i => TreePreviewState.DisplayNameOf(_sections.Trees.Entries[i]));
                break;
            case StudioTab.Statues:
                Grid.LayoutRows(view, NameColumns, NameRowH, _sections.VisibleCount, _sections.Visible);
                DrawNames(ui, i => _sections.Statues.Entries[i].ToString());
                break;
            case StudioTab.Quests:
                Grid.LayoutSquares(view, SlotSize, _sections.VisibleCount, _sections.Visible);
                DrawQuestIcons(ui, questIcon);
                break;
        }
    }

    private void DrawItems(UIRenderer ui)
    {
        foreach (var (rect, index) in Grid.Slots)
        {
            var entry = _sections.Items[index];
            StudioWidgets.Slot(ui, rect, entry.Id == _sections.Editor.SelectedId);
            if (entry.IsBlock) DrawBlock(ui, rect, entry.Id);
            else DrawItem(ui, rect, entry.Id);
        }
    }

    private void DrawQuestIcons(UIRenderer ui, QuestType? selected)
    {
        foreach (var (rect, index) in Grid.Slots)
        {
            var entry = _sections.QuestIcons.Visible[index];
            StudioWidgets.Slot(ui, rect, selected != null && entry.Is(selected));
            switch (entry.Kind)
            {
                case IconKind.Block:
                    DrawBlock(ui, rect, entry.Id);
                    break;
                case IconKind.Item:
                    DrawItem(ui, rect, entry.Id);
                    break;
                case IconKind.Entity:
                    DrawPortrait(ui, rect, entry.Key);
                    _tooltip.Name(ui, rect, entry.Name);
                    break;
            }
        }
    }

    // A cube for a block, a flat sprite for an item: the same mix the inventory rows show
    private void DrawBlock(UIRenderer ui, UiRect slot, ushort id)
    {
        ui.DrawBlockIcon(slot.Center, slot.Size.Y * 0.74f, id);
        _tooltip.Item(ui, slot, id);
    }

    private void DrawItem(UIRenderer ui, UiRect slot, ushort id)
    {
        ui.DrawItemSprite(slot.Center, slot.Size.Y * 0.72f, id, 0f, 0f);
        _tooltip.Item(ui, slot, id);
    }

    // The chest's model is previewed with the entities but is a block
    private void DrawPortrait(UIRenderer ui, UiRect slot, string entity)
    {
        if (EntityRegistry.TryGet(entity) != null)
            _portraits.Draw(ui, slot.Center, slot.Size.Y * 0.8f, entity);
        else if (ContentRegistry.TryResolveBlock(entity, out var block))
            DrawBlock(ui, slot, block);
    }

    // One row an entry: its picture in a square slot, then its name in a slot of its own
    private void DrawIconRows(UIRenderer ui, Func<int, string> nameOf, Action<UiRect, int> drawIcon)
    {
        var selected = _sections.SelectedEntry;
        foreach (var (row, index) in Grid.Slots)
        {
            var icon = UiRect.FromTopLeft(new Vector2(row.Left, row.Top), new Vector2(row.Size.Y));
            var nameLeft = icon.Right + Space.Xs;
            DrawName(ui, UiRect.FromTopLeft(new Vector2(nameLeft, row.Top), new Vector2(row.Right - nameLeft, row.Size.Y)),
                nameOf(index), index == selected);
            StudioWidgets.Slot(ui, icon, index == selected);
            drawIcon(icon, index);
        }
    }

    private void DrawNames(UIRenderer ui, Func<int, string> nameOf)
    {
        var selected = _sections.SelectedEntry;
        foreach (var (rect, index) in Grid.Slots)
            DrawName(ui, rect, nameOf(index), index == selected);
    }

    private static void DrawName(UIRenderer ui, UiRect slot, string name, bool selected)
    {
        StudioWidgets.Slot(ui, slot, selected);
        StudioWidgets.BodyMiddle(ui, name, slot.Inset(Space.Sm), selected ? AccentAmber : Paint);
    }

    // A row across the panel's content
    private static UiRect Row(float top, float height) =>
        UiRect.FromTopLeft(new Vector2(Left, top), new Vector2(DevStudioUi.ContentWidth, height));
}
