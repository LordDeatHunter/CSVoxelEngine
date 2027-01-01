using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// Pure settings-page geometry (no GL): one framed panel under the title, a strip of tab chips
/// (<see cref="SettingsRows.Tabs"/>) and the shown tab's settings in two columns of section cards, each card a header
/// with its rows under it; a row is its label, its control (a switch, a slider track, the option arrows or a button)
/// and its value. Click hit-testing reads the same rectangles the renderer draws. Rows are addressed by their index
/// into <see cref="SettingsRows.All"/>; a row's place depends only on its own tab, so the geometry needs the shown
/// tab only to hit-test. Canvas units, Y down.
/// </summary>
public static class SettingsLayout
{
    public const float PanelWidth = 1640f;
    public const float PanelMargin = 32f;
    public const float Pad = 28f;
    public const float TitleHeight = 84f;
    public const float TabHeight = 44f;
    public const float TabWidth = 220f;
    public const float TabGap = 12f;
    /// <summary>Space from the tab strip's top to the first section card.</summary>
    public const float TabStripHeight = TabHeight + 20f;
    /// <summary>A button row's button width.</summary>
    public const float ButtonWidth = 180f;
    public const float ColumnGap = 28f;
    public const float SectionGap = 18f;
    public const float SectionHeader = 42f;
    public const float SectionPad = 10f;
    public const float RowHeight = 44f;
    public const float LabelWidth = 360f;
    public const float ValueWidth = 120f;
    public const float TrackHeight = 10f;
    public const float BackHeight = 56f;

    /// <summary>The on/off switch's size.</summary>
    public static Vector2 SwitchSize => new(56f, 26f);

    /// <summary>A slider's knob.</summary>
    public static Vector2 KnobSize => new(16f, 28f);

    /// <summary>The square arrow chips either side of an options row's value.</summary>
    public const float ArrowSize = 32f;

    /// <summary>The page's panel.</summary>
    public static UiRect Panel(Vector2 screenSize) => UiRect.FromTopLeft(
        new Vector2((screenSize.X - PanelWidth) * 0.5f, PanelMargin),
        new Vector2(PanelWidth, screenSize.Y - 2f * PanelMargin));

    /// <summary>Top edge of the title text.</summary>
    public static float TitleTop(Vector2 screenSize) => Panel(screenSize).Top + Pad;

    /// <summary>Tab chip <paramref name="tab"/> of the strip under the title, the chips centered as a row.</summary>
    public static UiRect TabRect(int tab, Vector2 screenSize)
    {
        var count = SettingsRows.Tabs.Length;
        var left = screenSize.X * 0.5f - (count * TabWidth + (count - 1) * TabGap) * 0.5f;
        return UiRect.FromTopLeft(new Vector2(left + tab * (TabWidth + TabGap), Panel(screenSize).Top + TitleHeight),
            new Vector2(TabWidth, TabHeight));
    }

    public static float ColumnWidth => (PanelWidth - 2f * Pad - ColumnGap) * 0.5f;

    private static float ColumnLeft(int column, Vector2 screenSize) =>
        Panel(screenSize).Left + Pad + column * (ColumnWidth + ColumnGap);

    /// <summary>The card of a section (a name from <see cref="SettingsRows.Sections"/>), placed on its own tab.</summary>
    public static UiRect SectionRect(string section, Vector2 screenSize)
    {
        var (tab, column, index) = Locate(section);
        var top = Panel(screenSize).Top + TitleHeight + TabStripHeight;
        var names = SettingsRows.Tabs[tab].Columns[column];
        for (var i = 0; i < index; i++)
            top += SectionHeight(names[i]) + SectionGap;
        return UiRect.FromTopLeft(new Vector2(ColumnLeft(column, screenSize), top),
            new Vector2(ColumnWidth, SectionHeight(section)));
    }

    private static float SectionHeight(string section) =>
        SectionHeader + SettingsRows.RowsInSection(section).Length * RowHeight + SectionPad;

    /// <summary>The row of an index into <see cref="SettingsRows.All"/>, inside its section's card.</summary>
    public static UiRect RowRect(int row, Vector2 screenSize)
    {
        var section = SettingsRows.All[row].Section;
        var card = SectionRect(section, screenSize);
        var place = Array.IndexOf(SettingsRows.RowsInSection(section), row);
        return UiRect.FromTopLeft(new Vector2(card.Left, card.Top + SectionHeader + place * RowHeight),
            new Vector2(card.Size.X, RowHeight));
    }

    /// <summary>Left edge of a row's label; <see cref="LabelWidth"/> wide.</summary>
    public static float LabelLeft(int row, Vector2 screenSize) => RowRect(row, screenSize).Left + 16f;

    /// <summary>The control's box: between the label and the value.</summary>
    public static UiRect ControlRect(int row, Vector2 screenSize)
    {
        var r = RowRect(row, screenSize);
        var left = r.Left + 16f + LabelWidth + 12f;
        var right = r.Right - 16f - ValueWidth;
        return UiRect.FromTopLeft(new Vector2(left, r.Top + 6f), new Vector2(right - left, r.Size.Y - 12f));
    }

    /// <summary>Right edge the value text aligns to.</summary>
    public static float ValueRight(int row, Vector2 screenSize) => RowRect(row, screenSize).Right - 16f;

    /// <summary>A slider's track: the control box's width, <see cref="TrackHeight"/> tall, centered in it.</summary>
    public static UiRect TrackRect(int row, Vector2 screenSize)
    {
        var c = ControlRect(row, screenSize);
        var inset = KnobSize.X * 0.5f;
        return new UiRect(c.Center, new Vector2(c.Size.X - 2f * inset, TrackHeight));
    }

    /// <summary>A toggle's switch, centered in the control box.</summary>
    public static UiRect SwitchRect(int row, Vector2 screenSize) => new(ControlRect(row, screenSize).Center, SwitchSize);

    /// <summary>A button row's button, centered in the control box.</summary>
    public static UiRect ButtonRect(int row, Vector2 screenSize)
    {
        var c = ControlRect(row, screenSize);
        return new UiRect(c.Center, new Vector2(MathF.Min(ButtonWidth, c.Size.X), c.Size.Y));
    }

    /// <summary>An options row's left (previous) and right (next) arrow chips at the control box's ends.</summary>
    public static (UiRect Previous, UiRect Next) ArrowRects(int row, Vector2 screenSize)
    {
        var c = ControlRect(row, screenSize);
        var size = new Vector2(ArrowSize);
        return (new UiRect(new Vector2(c.Left + ArrowSize * 0.5f, c.Center.Y), size),
            new UiRect(new Vector2(c.Right - ArrowSize * 0.5f, c.Center.Y), size));
    }

    public static Vector2 BackCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, Panel(screenSize).Bottom - Pad - BackHeight * 0.5f);

    public static Vector2 BackSize => new(PauseMenuLayout.ButtonWidth, BackHeight);

    /// <summary>What a click at <paramref name="point"/> lands on: the popup's buttons while one is up, else the shown tab.</summary>
    public static SettingsHit HitAt(Vector2 point, Vector2 screenSize, SettingsMenuView view) => view.Prompt is { } prompt
        ? RestartPromptLayout.HitAt(point, screenSize, prompt)
        : HitAt(point, screenSize, view.Tab);

    /// <summary>What a click at <paramref name="point"/> lands on while tab <paramref name="tab"/> shows: BACK, a
    /// tab chip, or a row of that tab (a button row only on its button, a disabled row nowhere).</summary>
    public static SettingsHit HitAt(Vector2 point, Vector2 screenSize, int tab)
    {
        if (new UiRect(BackCenter(screenSize), BackSize).Contains(point))
            return new SettingsHit(SettingsHitKind.Back);
        for (var t = 0; t < SettingsRows.Tabs.Length; t++)
            if (TabRect(t, screenSize).Contains(point))
                return new SettingsHit(SettingsHitKind.Tab, t);

        for (var row = 0; row < SettingsRows.All.Length; row++)
        {
            if (SettingsRows.TabOf(SettingsRows.All[row].Section) != tab || !RowRect(row, screenSize).Contains(point)) continue;
            var control = ControlRect(row, screenSize);
            return SettingsRows.All[row] switch
            {
                ToggleRow => new SettingsHit(SettingsHitKind.Toggle, row),
                ButtonRow => ButtonRect(row, screenSize).Contains(point)
                    ? new SettingsHit(SettingsHitKind.Button, row)
                    : new SettingsHit(SettingsHitKind.None),
                SliderRow => new SettingsHit(SettingsHitKind.Slider, row, SliderFraction(point.X, row, screenSize)),
                OptionsRow { Disabled: { } disabled } when disabled() != null => new SettingsHit(SettingsHitKind.None),
                // A click on the label counts as the far end: forward, like the right arrow
                OptionsRow => new SettingsHit(SettingsHitKind.Options, row, point.X < control.Left
                    ? 1f
                    : MathUtils.Clamp01((point.X - control.Left) / control.Size.X)),
                _ => new SettingsHit(SettingsHitKind.None),
            };
        }
        return new SettingsHit(SettingsHitKind.None);
    }

    public static float SliderFraction(float x, int row, Vector2 screenSize)
    {
        var track = TrackRect(row, screenSize);
        return MathUtils.Clamp01((x - track.Left) / track.Size.X);
    }

    public static float SliderValue(SliderRow row, float fraction) =>
        row.Min + fraction * (row.Max - row.Min);

    /// <summary>The step an options click takes: back on the control's left arrow, forward anywhere else on the row
    /// (the right arrow, the value, the label).</summary>
    public static int OptionStep(float fraction, int row, Vector2 screenSize)
    {
        var control = ControlRect(row, screenSize);
        return fraction * control.Size.X <= ArrowSize ? -1 : 1;
    }

    private static (int Tab, int Column, int Index) Locate(string section)
    {
        for (var t = 0; t < SettingsRows.Tabs.Length; t++)
        for (var c = 0; c < SettingsRows.Tabs[t].Columns.Length; c++)
        {
            var i = Array.IndexOf(SettingsRows.Tabs[t].Columns[c], section);
            if (i >= 0) return (t, c, i);
        }
        throw new ArgumentException($"no settings section named '{section}'", nameof(section));
    }
}
