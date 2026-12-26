using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.App;
using VoxelEngine.Content.Quests;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.DevStudio.Widgets;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio;

/// <summary>
/// Immediate-mode UI for DevStudio in the game's own look (<see cref="StudioWidgets"/>): the left panel that picks a
/// section and an entry of it (<see cref="SectionPanel"/>), a right panel sized to what the
/// section edits, and on the animated sections a dock along the bottom of the viewport with one chip per animation mode over
/// the timeline (progress, speed, loop). ITEMS edits the selected item's display and held transforms, TREES holds
/// STEP -/STEP +/MATURE, REGROW and the growth step slider (<see cref="TreeStepSlider"/>) over
/// <see cref="TreePreviewState"/>, ENTITIES only names the entity, STATUES poses a garden
/// statue (<see cref="StatuePreviewState"/>), and on QUESTS the quest page draws the right
/// panel's content and the kind filters over the grid itself. Everything is laid out in canvas units
/// (<see cref="UIRenderer.ScreenSize"/>); geometry is rebuilt each <see cref="Draw"/> and kept so the next frame's
/// mouse-down can hit-test it, mirroring how the game's panels work.
/// </summary>
internal sealed class DevStudioUi
{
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
    // Under the section picker: the search field, then a section's chips, then its list
    internal const float GridHeaderTop = Pad + Inner + ChipH + Space.Sm;
    // A section header's line, and the gap it keeps over the first row under it
    private const float SectionH = 22f;
    private const float SectionGap = 6f;
    private const float NoteH = 22f;
    // The dock: the narrowest it is drawn at, a mode chip's least width, and the timeline's fixed parts
    private const float MinDockWidth = 480f;
    private const float ModeChipWidth = 100f;
    private const float SpeedWidth = 180f;
    private const float LoopWidth = 110f;

    private readonly StudioSections _sections;
    // Where the dock sits this frame (null when the tab has none, or the viewport is too narrow for it).
    private UiRect? _dock;

    private readonly List<DebugSlider> _sliders = new();
    private readonly List<(UiRect Rect, DebugButton Button, int Arg, string Label, bool Enabled, bool Active, bool Chip)> _buttons = new();
    // The right panel's section headers and its dim one-line notes, as (text, left, center y)
    private readonly List<(string Text, float Left, float CenterY)> _headers = new();
    private readonly List<(string Text, float Left, float CenterY)> _notes = new();

    /// <param name="picked">Told the entry a press in the left panel's list picked.</param>
    internal DevStudioUi(StudioSections sections, TextFieldKeys keys, EntityPortraits portraits, StudioTooltip tooltip,
        Action<int> picked)
    {
        _sections = sections;
        List = new SectionPanel(sections, keys, portraits, tooltip, picked);
    }

    /// <summary>The left panel: the section picker, the search and the open section's list.</summary>
    internal SectionPanel List { get; }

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

    /// <summary>Whether <paramref name="point"/> is over the left panel, whose list the wheel then scrolls.</summary>
    public bool OverList(Vector2 point) => point.X <= Pad + PanelWidth;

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

    /// <summary>Draws the panels of the open section.</summary>
    /// <param name="questIcon">The quest whose icon the QUESTS grid highlights.</param>
    public void Draw(UIRenderer ui, bool firstPerson, QuestType? questIcon, float time)
    {
        var screen = ui.ScreenSize;
        var tab = _sections.Tab;
        _sliders.Clear();
        _buttons.Clear();
        _headers.Clear();
        _notes.Clear();
        _dock = null;

        // The right panel ends under what its section put in it; the quest page fills the whole height itself.
        var right = screen.X - Pad - PanelWidth + Inner;
        var contentBottom = tab switch
        {
            StudioTab.Entities => SubtitleY + TextSize.Body * 0.5f,
            StudioTab.Trees => BuildTreeControls(_sections.Trees, right),
            StudioTab.Machines => BuildMachineControls(_sections.Machines.Shown, right),
            StudioTab.Statues => BuildStatueControls(_sections.Statues, right),
            StudioTab.Quests => screen.Y - Pad - Inner,
            _ => BuildItemControls(_sections.Editor, right, firstPerson),
        };
        if (_sections.Clock is { } timeline) BuildTimeline(screen, timeline);

        List.Draw(ui, questIcon, time);
        // Over the quest canvas nothing may show through a panel.
        ui.DrawPanelFrame(UiRect.FromTopLeft(new Vector2(screen.X - Pad - PanelWidth, Pad),
            new Vector2(PanelWidth, contentBottom + Inner - Pad)), tab == StudioTab.Quests);
        if (_dock is { } dock)
            ui.DrawPanelFrame(dock);

        switch (tab)
        {
            case StudioTab.Entities:
                DrawEntityTitle(ui, _sections.Entities, right);
                break;
            case StudioTab.Trees:
                DrawTreeTitle(ui, _sections.Trees, right);
                break;
            case StudioTab.Machines:
                DrawMachineTitle(ui, _sections.Machines.Shown, right);
                break;
            case StudioTab.Statues:
                var statues = _sections.Statues;
                StudioWidgets.Title(ui, "Garden statue", right, TitleY, ContentWidth);
                StudioWidgets.Caption(ui, $"plinth sign: {statues.Entries[statues.SelectedIndex]}", right, SubtitleY, ContentWidth);
                break;
            case StudioTab.Items:
                DrawItemTitle(ui, _sections.Editor, right, _sections.Status);
                break;
        }
        DrawControls(ui);
    }

    // The dock of the open section: a chip for each of its animation modes over the timeline
    private void BuildTimeline(Vector2 screen, AnimationClock timeline)
    {
        switch (_sections.Tab)
        {
            case StudioTab.Entities:
                var entities = _sections.Entities;
                BuildDock(screen, timeline, DebugButton.EntityMode, entities.Modes.Count,
                    i => entities.Modes[i].ToUpperInvariant(),
                    i => string.Equals(entities.Modes[i], entities.Mode, StringComparison.OrdinalIgnoreCase));
                break;
            case StudioTab.Machines:
                var machines = _sections.Machines.Shown;
                BuildDock(screen, timeline, DebugButton.MachineMode, machines.Modes.Count,
                    i => machines.Modes[i].ToUpperInvariant(), i => machines.Modes[i] == machines.Mode);
                break;
            case StudioTab.Items:
                BuildDock(screen, timeline, DebugButton.PlayerMode, PlayerPreviewState.AllModes.Count,
                    i => PlayerPreviewState.LabelOf(PlayerPreviewState.AllModes[i]),
                    i => string.Equals(PlayerPreviewState.AllModes[i], _sections.Player.Mode, StringComparison.OrdinalIgnoreCase));
                break;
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
        _headers.Add((text, left, y + SectionH * 0.5f));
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

    private static void DrawMachineTitle(UIRenderer ui, MachinePreviewState machines, float left)
    {
        StudioWidgets.Title(ui, machines.Selected?.DisplayName ?? "No machines", left, TitleY, ContentWidth);
        var note = machines.Work is { } work
            ? work.Orb is { } orb ? $"{orb.Amount} units in the orb" : $"{work.GasUnits} units of gas"
            : machines.PartCount > 0 ? $"{machines.PartCount} moving parts"
            : $"{machines.Size}x{machines.Size}x{machines.Size} blocks";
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
        foreach (var (text, left, centerY) in _headers)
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
