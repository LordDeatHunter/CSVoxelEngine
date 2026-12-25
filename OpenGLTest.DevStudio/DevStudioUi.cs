using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Items;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio;

/// <summary>
/// Immediate-mode UI for DevStudio in the game's own look (<see cref="StudioWidgets"/>): a left panel with the
/// tab chips over a scrolled grid (items, entities, tree species or the quest icons), a right panel sized to what the
/// tab edits, and on the animated tabs a dock along the bottom of the viewport with one chip per animation mode over
/// the timeline (progress, speed, loop). ITEMS edits the selected item's display and held transforms, TREES holds
/// STEP -/STEP +/MATURE, REGROW and the growth step slider (<see cref="TreeStepSlider"/>) over
/// <see cref="TreePreviewState"/>, ENTITIES only names the entity, STATUES poses a garden
/// statue (<see cref="StatuePreviewState"/>), and on QUESTS the quest page draws the right
/// panel's content and the grid's header itself. Everything is laid out in canvas units
/// (<see cref="UIRenderer.ScreenSize"/>); geometry is rebuilt each <see cref="Draw"/> and kept so the next frame's
/// mouse-down can hit-test it, mirroring how the game's panels work.
/// </summary>
public sealed class DevStudioUi
{
    public readonly record struct GridEntry(ushort Id, string Name, bool IsBlock);

    /// <summary>The trees tab's growth step slider, which the program drags by label.</summary>
    public const string TreeStepSlider = "Step";

    /// <summary>The timeline's sliders, which the program drags by label: how far through the animation it is
    /// (scrubbing it stops the clock) and the playback speed.</summary>
    public const string ProgressSlider = "Progress (s)";
    public const string SpeedSlider = "Speed (x)";

    // The side panels' margin, width and inner padding (the standard panel frame's: its rim and medium padding),
    // which the QUESTS page lays its canvas and its right panel out by.
    internal const float Pad = Space.Md;
    internal const float PanelWidth = 368f;
    internal const float Inner = Space.Lg;
    internal const float ContentWidth = PanelWidth - Inner * 2f;
    internal const float ButtonH = 30f;
    internal const float ChipH = 26f;
    // A right panel's title line, the line under it, and where its controls start
    internal const float TitleY = Pad + Inner + TextSize.Head * 0.5f;
    internal const float SubtitleY = TitleY + TextSize.Head * 0.5f + Space.Sm + TextSize.Body * 0.5f;
    internal const float ControlsTop = SubtitleY + TextSize.Body * 0.5f + Space.Md;
    // Under the tab chips: the grid's header, then the grid. The QUESTS header is a search field over the kind
    // filters, which the quest page lays out and draws.
    internal const float GridHeaderTop = Pad + Inner + ChipH + Space.Sm;
    private const float HeaderH = 28f;
    internal const float QuestHeaderH = 28f + Space.Xs + ChipH + Space.Sm;
    private const float SlotSize = 48f;
    private const float SlotGap = 6f;
    // Entities and tree species have no icon, so their slots are wide enough to hold the name.
    private const int NameColumns = 2;
    private const float NameSlotH = 30f;
    private const float ScrollbarW = 6f;
    // A section header's line, and the gap it keeps over the first row under it
    private const float SectionH = 22f;
    private const float SectionGap = 6f;
    private const float NoteH = 22f;
    // The dock: the narrowest it is drawn at, a mode chip's least width, and the timeline's fixed parts
    private const float MinDockWidth = 480f;
    private const float ModeChipWidth = 100f;
    private const float SpeedWidth = 180f;
    private const float LoopWidth = 110f;

    public IReadOnlyList<GridEntry> Entries { get; }

    private int _columns = 6;
    private int _visibleRows = 1;
    // One scroll position per tab, so switching back to ITEMS finds the grid where it was left.
    private readonly int[] _scrollByTab = new int[Enum.GetValues<StudioTab>().Length];
    private StudioTab _tab;
    private int _gridCount;
    private float _gridTop;
    private float _rowStride;
    // Where the dock sits this frame (null when the tab has none, or the viewport is too narrow for it).
    private UiRect? _dock;

    private readonly List<(UiRect Rect, int Entry)> _slots = new();
    private readonly List<DebugSlider> _sliders = new();
    private readonly List<(UiRect Rect, DebugButton Button, int Arg, string Label, bool Enabled, bool Active, bool Chip)> _buttons = new();
    // The right panel's section headers and its dim one-line notes, as (text, left, center y)
    private readonly List<(string Text, float Left, float CenterY)> _sections = new();
    private readonly List<(string Text, float Left, float CenterY)> _notes = new();

    public DevStudioUi()
    {
        var entries = new List<GridEntry>();
        foreach (var (id, item) in ItemRegistry.ById)
            entries.Add(new GridEntry(id, item.Name, !ItemRegistry.IsItem(id)));
        entries.Sort((a, b) =>
        {
            if (a.IsBlock != b.IsBlock) return a.IsBlock ? 1 : -1;
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });
        Entries = entries;
    }

    public int Scroll => _scrollByTab[(int)_tab];

    public void ScrollBy(int rows)
    {
        var max = Math.Max(0, TotalRows() - _visibleRows);
        _scrollByTab[(int)_tab] = Math.Clamp(Scroll + rows, 0, max);
    }

    public int? SlotAt(Vector2 point)
    {
        foreach (var (rect, entry) in _slots)
            if (rect.Contains(point))
                return entry;
        return null;
    }

    /// <summary>The slider whose track (and the knob's overhang) is under <paramref name="point"/>.</summary>
    public DebugSlider? SliderAt(Vector2 point)
    {
        foreach (var slider in _sliders)
        {
            if (MathF.Abs(point.X - slider.TrackCenter.X) <= slider.TrackSize.X * 0.5f
                && point.Y >= slider.Row.Center.Y && point.Y <= slider.Row.Bottom)
                return slider;
        }
        return null;
    }

    public DebugSlider? Slider(string label)
    {
        foreach (var slider in _sliders)
            if (slider.Label == label)
                return slider;
        return null;
    }

    public bool OverGrid(Vector2 point) => point.X <= Pad + PanelWidth;

    /// <summary>The enabled button under <paramref name="point"/> and its argument (the mode
    /// index for <see cref="DebugButton.EntityMode"/>, 0 otherwise); only buttons the last
    /// <see cref="Draw"/> built can be hit.</summary>
    public (DebugButton Button, int Arg)? ButtonAt(Vector2 point)
    {
        foreach (var (rect, button, arg, _, enabled, _, _) in _buttons)
            if (enabled && rect.Contains(point))
                return (button, arg);
        return null;
    }

    public static float Fraction(DebugSlider slider, float x) => Math.Clamp(
        (x - (slider.TrackCenter.X - slider.TrackSize.X * 0.5f)) / slider.TrackSize.X, 0f, 1f);

    public static float ValueAt(DebugSlider slider, float x) =>
        slider.Min + Fraction(slider, x) * (slider.Max - slider.Min);

    public void Draw(UIRenderer ui, ItemDisplayEditor editor, EntityPreviewState entities, TreePreviewState trees,
        MachinePreviewState machines, StatuePreviewState statues, StudioTab tab, PlayerPreviewState player, string status, bool firstPerson,
        AnimationClock? timeline = null, QuestIconPicker? questIcons = null, QuestType? questIcon = null)
    {
        var screen = ui.ScreenSize;
        _tab = tab;
        _sliders.Clear();
        _buttons.Clear();
        _sections.Clear();
        _notes.Clear();
        _dock = null;
        BuildTabs(tab);
        var count = tab switch
        {
            StudioTab.Entities => entities.Entries.Count,
            StudioTab.Trees => trees.Entries.Count,
            StudioTab.Machines => machines.Entries.Count,
            StudioTab.Statues => statues.Entries.Count,
            StudioTab.Quests => questIcons?.Visible.Count ?? 0,
            _ => Entries.Count,
        };
        BuildGrid(screen, count, tab, tab is StudioTab.Entities or StudioTab.Trees or StudioTab.Machines or StudioTab.Statues);

        // The right panel ends under what its tab put in it; the quest page fills the whole height itself.
        var right = screen.X - Pad - PanelWidth + Inner;
        var contentBottom = tab switch
        {
            StudioTab.Entities => SubtitleY + TextSize.Body * 0.5f,
            StudioTab.Trees => BuildTreeControls(trees, right),
            StudioTab.Machines => BuildMachineControls(machines, right),
            StudioTab.Statues => BuildStatueControls(statues, right),
            StudioTab.Quests => screen.Y - Pad - Inner,
            _ => BuildItemControls(editor, right, firstPerson),
        };
        if (timeline != null && tab == StudioTab.Entities)
            BuildDock(screen, timeline, DebugButton.EntityMode, entities.Modes.Count,
                i => entities.Modes[i].ToUpperInvariant(),
                i => string.Equals(entities.Modes[i], entities.Mode, StringComparison.OrdinalIgnoreCase));
        else if (timeline != null && tab == StudioTab.Machines)
            BuildDock(screen, timeline, DebugButton.MachineMode, machines.Modes.Count,
                i => machines.Modes[i].ToUpperInvariant(), i => machines.Modes[i] == machines.Mode);
        else if (timeline != null && tab == StudioTab.Items)
            BuildDock(screen, timeline, DebugButton.PlayerMode, PlayerPreviewState.AllModes.Count,
                i => PlayerPreviewState.LabelOf(PlayerPreviewState.AllModes[i]),
                i => string.Equals(PlayerPreviewState.AllModes[i], player.Mode, StringComparison.OrdinalIgnoreCase));

        // Over the quest canvas nothing may show through a panel.
        var opaque = tab == StudioTab.Quests;
        ui.DrawPanelFrame(UiRect.FromTopLeft(new Vector2(Pad), new Vector2(PanelWidth, screen.Y - Pad * 2f)), opaque);
        ui.DrawPanelFrame(UiRect.FromTopLeft(new Vector2(screen.X - Pad - PanelWidth, Pad),
            new Vector2(PanelWidth, contentBottom + Inner - Pad)), opaque);
        if (_dock is { } dock)
            ui.DrawPanelFrame(dock);

        switch (tab)
        {
            case StudioTab.Entities:
                DrawGridHeader(ui, $"ENTITIES ({entities.Entries.Count})");
                DrawNameGrid(ui, entities.SelectedIndex, i => entities.Entries[i].DisplayName);
                DrawEntityTitle(ui, entities, right);
                break;
            case StudioTab.Trees:
                DrawGridHeader(ui, $"TREES ({trees.Entries.Count})");
                DrawNameGrid(ui, trees.SelectedIndex, i => TreePreviewState.DisplayNameOf(trees.Entries[i]));
                DrawTreeTitle(ui, trees, right);
                break;
            case StudioTab.Machines:
                DrawGridHeader(ui, $"MACHINES ({machines.Entries.Count})");
                DrawNameGrid(ui, machines.SelectedIndex, i => machines.Entries[i].DisplayName);
                StudioWidgets.Title(ui, machines.Selected?.DisplayName ?? "No machines", right, TitleY, ContentWidth);
                StudioWidgets.Caption(ui, $"{machines.Selected?.BakedModel?.Parts.Length ?? 0} moving parts", right,
                    SubtitleY, ContentWidth);
                break;
            case StudioTab.Statues:
                DrawGridHeader(ui, $"STATUES ({statues.Entries.Count})");
                DrawNameGrid(ui, statues.SelectedIndex, i => statues.Entries[i].ToString());
                StudioWidgets.Title(ui, "Garden statue", right, TitleY, ContentWidth);
                StudioWidgets.Caption(ui, $"plinth sign: {statues.Entries[statues.SelectedIndex]}", right, SubtitleY, ContentWidth);
                break;
            case StudioTab.Quests when questIcons != null:
                DrawQuestIcons(ui, questIcons, questIcon);
                break;
            default:
                DrawGridHeader(ui, $"ITEMS ({Entries.Count})");
                DrawGrid(ui, editor.SelectedId);
                DrawItemTitle(ui, editor, right, status);
                break;
        }
        DrawScrollbar(ui);
        DrawControls(ui);
    }

    private static readonly (DebugButton Button, StudioTab Tab, string Label)[] Tabs =
    [
        (DebugButton.TabItems, StudioTab.Items, "ITEMS"),
        (DebugButton.TabEntities, StudioTab.Entities, "ENTITIES"),
        (DebugButton.TabTrees, StudioTab.Trees, "TREES"),
        (DebugButton.TabMachines, StudioTab.Machines, "MACHINES"),
        (DebugButton.TabStatues, StudioTab.Statues, "STATUES"),
        (DebugButton.TabQuests, StudioTab.Quests, "QUESTS"),
    ];

    // A tab's side padding, in letters of its label, when the row's width is shared out
    private const int TabPadLetters = 3;

    private void BuildTabs(StudioTab tab)
    {
        // Each tab is as wide as its label's share of the row, so ENTITIES is not lettered smaller than ITEMS.
        var letters = 0;
        foreach (var entry in Tabs) letters += entry.Label.Length + TabPadLetters;
        var room = ContentWidth - Space.Xs * (Tabs.Length - 1);
        var left = Pad + Inner;
        foreach (var (button, target, label) in Tabs)
        {
            var width = room * (label.Length + TabPadLetters) / letters;
            AddButton(Row(left, Pad + Inner, width, ChipH), button, label, true, tab == target, chip: true);
            left += width + Space.Xs;
        }
    }

    private void BuildGrid(Vector2 screen, int count, StudioTab tab, bool nameSlots)
    {
        _slots.Clear();
        _gridCount = count;

        // The scrollbar keeps its own column at the panel's right edge.
        var available = ContentWidth - ScrollbarW - Space.Xs;
        var slotSize = nameSlots
            ? new Vector2((available - (NameColumns - 1) * SlotGap) / NameColumns, NameSlotH)
            : new Vector2(SlotSize);
        _columns = nameSlots ? NameColumns : Math.Max(1, (int)((available + SlotGap) / (SlotSize + SlotGap)));
        var strideX = slotSize.X + SlotGap;
        _rowStride = slotSize.Y + SlotGap;
        var gridWidth = _columns * slotSize.X + (_columns - 1) * SlotGap;
        var gridLeft = Pad + Inner + (available - gridWidth) * 0.5f;
        _gridTop = GridHeaderTop + (tab == StudioTab.Quests ? QuestHeaderH : HeaderH);
        _visibleRows = Math.Max(1, (int)((screen.Y - Pad - Inner - _gridTop + SlotGap) / _rowStride));

        var scroll = _scrollByTab[(int)tab] = Math.Clamp(_scrollByTab[(int)tab], 0,
            Math.Max(0, TotalRows() - _visibleRows));

        for (var row = 0; row < _visibleRows; row++)
        {
            for (var col = 0; col < _columns; col++)
            {
                var index = (scroll + row) * _columns + col;
                if (index >= count) return;

                _slots.Add((UiRect.FromTopLeft(
                    new Vector2(gridLeft + col * strideX, _gridTop + row * _rowStride), slotSize), index));
            }
        }
    }

    // The facing button: every shape the block can be placed in, in turn. Returns where the content ends.
    private float BuildMachineControls(MachinePreviewState machines, float left)
    {
        AddButton(Row(left, ControlsTop, ContentWidth, ButtonH), DebugButton.MachineFacing,
            $"FACING: {machines.ShapeName}", machines.ShapeCount > 1, false);
        return ControlsTop + ButtonH;
    }

    // The gift button over the sliders of the head, the arms and the last tremor. Returns where the content ends.
    private float BuildStatueControls(StatuePreviewState statues, float left)
    {
        AddButton(Row(left, ControlsTop, ContentWidth, ButtonH), DebugButton.StatueGift, $"HOLDS: {statues.GiftName}", true, false);
        var first = _sliders.Count;
        AddSlider("Head yaw", -90f, 90f, 0, () => statues.HeadYaw, v => statues.HeadYaw = v);
        AddSlider("Head pitch", -60f, 60f, 0, () => statues.HeadPitch, v => statues.HeadPitch = v);
        AddSlider("Arms", 0f, 1f, 2, () => statues.Arms, v => statues.Arms = v);
        AddSlider("Tremor", 0f, 1f, 2, () => statues.Tremor, v => statues.Tremor = v);
        return PlaceSliders(first, left, ControlsTop + ButtonH + Space.Md);
    }

    // STEP -/STEP +/MATURE, REGROW, the growth step slider and what the shown tree is made of. Returns where the
    // content ends.
    private float BuildTreeControls(TreePreviewState trees, float left)
    {
        var y = ControlsTop;
        var enabled = trees.Selected != null;

        var steps = new TabStripLayout(Row(left, y, ContentWidth, ButtonH), 3, Space.Sm);
        AddButton(steps.Tab(0), DebugButton.TreeStepDown, "STEP -", enabled && trees.Step > 0, false);
        AddButton(steps.Tab(1), DebugButton.TreeStepUp, "STEP +", enabled && trees.Step < trees.MaxStep, false);
        AddButton(steps.Tab(2), DebugButton.TreeMature, "MATURE", enabled,
            enabled && trees.Step == trees.MaturitySteps);
        y += ButtonH + Space.Sm;
        AddButton(Row(left, y, ContentWidth, ButtonH), DebugButton.TreeRegrow, "REGROW (NEW SEED)", enabled, false);
        y += ButtonH;
        if (!enabled) return y;

        y += Space.Md;
        // At least 1 wide, so a species that could never grow still draws a sane track.
        AddSlider(TreeStepSlider, 0f, Math.Max(1, trees.MaxStep), 0, () => trees.Step,
            v => trees.SetStep((int)MathF.Round(v)));
        y = PlaceSliders(_sliders.Count - 1, left, y) + Space.Sm;

        // Flat preview ground carves nothing, so the roots feature never grows here.
        y = AddNote($"wood {trees.WoodCount}  leaves {trees.Cells.Count - trees.WoodCount}", left, y);
        if (!trees.FeaturesApplied)
            y = AddNote("features at maturity", left, y);
        return AddNote("flat ground: no roots", left, y);
    }

    // The view toggle, the display sliders (a pure item's), the held ones, and SAVE / RELOAD / RESET. Returns where
    // the content ends.
    private float BuildItemControls(ItemDisplayEditor editor, float left, bool firstPerson)
    {
        var y = ControlsTop;
        AddButton(Row(left, y, ContentWidth, ButtonH), DebugButton.FirstPerson,
            firstPerson ? "VIEW: FIRST PERSON" : "VIEW: THIRD PERSON", true, firstPerson);
        y += ButtonH + Space.Md;

        if (editor.IsPureItem)
        {
            y = AddSection("DISPLAY", left, y);
            var first = _sliders.Count;
            AddDisplaySliders(editor);
            y = PlaceSliders(first, left, y) + Space.Sm;
        }
        y = AddSection("HELD", left, y);
        var held = _sliders.Count;
        AddRendererSliders(editor);
        y = PlaceSliders(held, left, y) + Space.Md;

        var actions = new TabStripLayout(Row(left, y, ContentWidth, ButtonH), 3, Space.Sm);
        AddButton(actions.Tab(0), DebugButton.Save, "SAVE", editor.IsPureItem, false);
        AddButton(actions.Tab(1), DebugButton.ReloadDisplay, "RELOAD", true, false);
        AddButton(actions.Tab(2), DebugButton.ResetPreview, "RESET", true, false);
        return y + ButtonH;
    }

    private void AddDisplaySliders(ItemDisplayEditor editor)
    {
        AddSlider("Rot pitch", -180f, 180f, 0, () => editor.Rotation.X,
            v => editor.Rotation = editor.Rotation with { X = v });
        AddSlider("Rot yaw", -180f, 180f, 0, () => editor.Rotation.Y,
            v => editor.Rotation = editor.Rotation with { Y = v });
        AddSlider("Rot roll", -180f, 180f, 0, () => editor.Rotation.Z,
            v => editor.Rotation = editor.Rotation with { Z = v });
        AddSlider("Trans X", -0.5f, 0.5f, 3, () => editor.Translation.X,
            v => editor.Translation = editor.Translation with { X = v });
        AddSlider("Trans Y", -0.5f, 0.5f, 3, () => editor.Translation.Y,
            v => editor.Translation = editor.Translation with { Y = v });
        AddSlider("Trans Z", -0.5f, 0.5f, 3, () => editor.Translation.Z,
            v => editor.Translation = editor.Translation with { Z = v });
        AddSlider("Display scale", 0.05f, 2f, 2, () => editor.Scale, v => editor.Scale = v);
    }

    private void AddRendererSliders(ItemDisplayEditor editor)
    {
        if (editor.IsPureItem)
        {
            AddSlider("Held scale", 0.05f, 2f, 2, () => editor.ItemHeldScale, v => editor.ItemHeldScale = v);
            AddSlider("Grip X", -0.3f, 0.3f, 3, () => editor.ItemGrip.X,
                v => editor.ItemGrip = editor.ItemGrip with { X = v });
            AddSlider("Grip Y", -0.3f, 0.3f, 3, () => editor.ItemGrip.Y,
                v => editor.ItemGrip = editor.ItemGrip with { Y = v });
            AddSlider("Grip Z", -0.3f, 0.3f, 3, () => editor.ItemGrip.Z,
                v => editor.ItemGrip = editor.ItemGrip with { Z = v });
            return;
        }

        AddSlider("Held scale", 0.05f, 2f, 2, () => editor.BlockHeldScale, v => editor.BlockHeldScale = v);
        AddSlider("Grip X", -0.3f, 0.3f, 3, () => editor.BlockGrip.X,
            v => editor.BlockGrip = editor.BlockGrip with { X = v });
        AddSlider("Grip Y", -0.3f, 0.3f, 3, () => editor.BlockGrip.Y,
            v => editor.BlockGrip = editor.BlockGrip with { Y = v });
        AddSlider("Grip Z", -0.3f, 0.3f, 3, () => editor.BlockGrip.Z,
            v => editor.BlockGrip = editor.BlockGrip with { Z = v });
    }

    private void AddSlider(string label, float min, float max, int decimals, Func<float> get, Action<float> set) =>
        _sliders.Add(new DebugSlider(label, min, max, decimals, get, set));

    // Stacks the sliders from index first on down a column. Returns where the column ends.
    private float PlaceSliders(int first, float left, float y)
    {
        for (var i = first; i < _sliders.Count; i++)
        {
            StudioWidgets.Place(_sliders[i], new Vector2(left, y), ContentWidth);
            y += StudioWidgets.SliderRowH;
        }
        return y;
    }

    private float AddSection(string text, float left, float y)
    {
        _sections.Add((text, left, y + SectionH * 0.5f));
        return y + SectionH + SectionGap;
    }

    private float AddNote(string text, float left, float y)
    {
        _notes.Add((text, left, y + NoteH * 0.5f));
        return y + NoteH;
    }

    // The dock along the bottom of the viewport, between the side panels: one chip per animation mode, in as many
    // rows as its width asks for, over the timeline's progress and speed sliders and the loop toggle.
    private void BuildDock(Vector2 screen, AnimationClock clock, DebugButton button, int modes,
        Func<int, string> label, Func<int, bool> active)
    {
        var left = Pad * 2f + PanelWidth;
        var width = screen.X - left * 2f;
        if (width < MinDockWidth) return;

        var inner = width - Inner * 2f;
        var perRow = Math.Max(1, (int)((inner + Space.Xs) / (ModeChipWidth + Space.Xs)));
        var rows = (modes + perRow - 1) / perRow;
        var chipsHeight = rows * (ChipH + Space.Xs) + (rows > 0 ? Space.Xs : 0f);
        var height = Inner * 2f + chipsHeight + StudioWidgets.SliderRowH;
        var top = screen.Y - Pad - height;
        _dock = UiRect.FromTopLeft(new Vector2(left, top), new Vector2(width, height));

        var x = left + Inner;
        var y = top + Inner;
        for (var i = 0; i < modes; i++)
        {
            var strip = new TabStripLayout(Row(x, y + i / perRow * (ChipH + Space.Xs), inner, ChipH), perRow, Space.Xs);
            AddButton(strip.Tab(i % perRow), button, label(i), true, active(i), i, chip: true);
        }
        y += chipsHeight;

        var progressWidth = inner - SpeedWidth - LoopWidth - Space.Lg * 2f;
        AddSlider(ProgressSlider, 0f, clock.Duration, 2, () => clock.Time, v => clock.Seek(v));
        StudioWidgets.Place(_sliders[^1], new Vector2(x, y), progressWidth);
        AddSlider(SpeedSlider, 0f, AnimationClock.MaxSpeed, 1, () => clock.Speed, v => clock.Speed = v);
        StudioWidgets.Place(_sliders[^1], new Vector2(x + progressWidth + Space.Lg, y), SpeedWidth);
        AddButton(Row(x + inner - LoopWidth, y + (StudioWidgets.SliderRowH - ChipH) * 0.5f, LoopWidth, ChipH),
            DebugButton.Loop, clock.Loop ? "LOOP ON" : "LOOP OFF", true, clock.Loop, chip: true);
    }

    private void AddButton(UiRect rect, DebugButton button, string label, bool enabled, bool active, int arg = 0,
        bool chip = false) =>
        _buttons.Add((rect, button, arg, label, enabled, active, chip));

    private static UiRect Row(float left, float top, float width, float height) =>
        UiRect.FromTopLeft(new Vector2(left, top), new Vector2(width, height));

    private int TotalRows() => (_gridCount + _columns - 1) / _columns;

    // Flat sprites for items, cubes for blocks: the same mix the inventory rows show.
    private void DrawGrid(UIRenderer ui, ushort selectedId)
    {
        foreach (var (rect, index) in _slots)
        {
            var entry = Entries[index];
            StudioWidgets.Slot(ui, rect, entry.Id == selectedId);
            if (entry.IsBlock)
                ui.DrawBlockIcon(rect.Center, SlotSize * 0.74f, entry.Id);
            else
                ui.DrawItemSprite(rect.Center, SlotSize * 0.72f, entry.Id, 0f, 0f);
        }
    }

    // The quest grid: cubes for blocks, sprites for items, models for entities, the selected quest's icon highlighted;
    // the quest page draws the header (search and filters) over it
    private void DrawQuestIcons(UIRenderer ui, QuestIconPicker icons, QuestType? selected)
    {
        foreach (var (rect, index) in _slots)
        {
            var entry = icons.Visible[index];
            StudioWidgets.Slot(ui, rect, selected != null && entry.Is(selected));
            switch (entry.Kind)
            {
                case IconKind.Block:
                    ui.DrawBlockIcon(rect.Center, SlotSize * 0.74f, entry.Id);
                    break;
                case IconKind.Item:
                    ui.DrawItemSprite(rect.Center, SlotSize * 0.72f, entry.Id, 0f, 0f);
                    break;
                case IconKind.Entity:
                    ui.EntityIcons.Draw(rect.Center, SlotSize * 0.8f, entry.Key);
                    break;
            }
        }
    }

    // No icon exists for a tree species (and an entity's would not say which one it is), so a slot is its name.
    private void DrawNameGrid(UIRenderer ui, int selected, Func<int, string> nameOf)
    {
        foreach (var (rect, index) in _slots)
        {
            StudioWidgets.Slot(ui, rect, index == selected);
            StudioWidgets.BodyMiddle(ui, nameOf(index), rect.Inset(Space.Sm), index == selected ? AccentAmber : Paint);
        }
    }

    private static void DrawGridHeader(UIRenderer ui, string header) =>
        ui.Bevel.SectionHeader(header, Pad + Inner, GridHeaderTop + HeaderH * 0.5f - Space.Xs, null);

    // The grid scrolls by whole rows, so the bar alone says where it is.
    private void DrawScrollbar(UIRenderer ui)
    {
        var view = _visibleRows * _rowStride - SlotGap;
        var track = Row(Pad + PanelWidth - Inner - ScrollbarW, _gridTop, ScrollbarW, view);
        ui.Bevel.Scrollbar(track, TotalRows() * _rowStride - SlotGap, view, Scroll * _rowStride);
    }

    private static void DrawItemTitle(UIRenderer ui, ItemDisplayEditor editor, float left, string status)
    {
        StudioWidgets.Title(ui, editor.DisplayName, left, TitleY, ContentWidth);
        if (!editor.IsPureItem && editor.HasSelection)
            StudioWidgets.Caption(ui, "block: not saved", left, SubtitleY, ContentWidth);
        else
            StudioWidgets.Body(ui, status, left, SubtitleY, ContentWidth, AccentAmber);
    }

    private static void DrawEntityTitle(UIRenderer ui, EntityPreviewState entities, float left)
    {
        StudioWidgets.Title(ui, entities.Selected?.DisplayName ?? "No entities", left, TitleY, ContentWidth);
        var note = entities.Selected == null ? ""
            : entities.HasClips ? $"{entities.Modes.Count} modes"
            : entities.PreviewMob != null ? "no clips: code-driven" : "no clips: rest pose";
        StudioWidgets.Caption(ui, note, left, SubtitleY, ContentWidth);
    }

    private static void DrawTreeTitle(UIRenderer ui, TreePreviewState trees, float left)
    {
        if (trees.Selected is not { } species)
        {
            StudioWidgets.Title(ui, "No tree species", left, TitleY, ContentWidth);
            return;
        }

        StudioWidgets.Title(ui, TreePreviewState.DisplayNameOf(species), left, TitleY, ContentWidth);
        StudioWidgets.Caption(ui, $"step {trees.Step}/{trees.MaxStep}  mature {trees.MaturitySteps}  seed {trees.Seed}",
            left, SubtitleY, ContentWidth);
    }

    private void DrawControls(UIRenderer ui)
    {
        foreach (var (text, left, centerY) in _sections)
            ui.Bevel.SectionHeader(text, left, centerY, null);
        foreach (var (text, left, centerY) in _notes)
            StudioWidgets.Caption(ui, text, left, centerY, ContentWidth);
        foreach (var (rect, _, _, label, enabled, active, chip) in _buttons)
        {
            if (chip) StudioWidgets.Chip(ui, rect, label, active);
            else StudioWidgets.Button(ui, rect, label, enabled, active);
        }
        foreach (var slider in _sliders)
            StudioWidgets.Slider(ui, slider);
    }
}
