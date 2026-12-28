using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The settings page the main menu and the pause menu share: a framed panel with the tab strip under the title and
/// the shown tab's two columns of section cards (<see cref="SettingsLayout"/>), each row its label in the body font,
/// its control (a sliding switch, a slider track with an amber fill and a knob, the option arrows either side of the
/// value, or a button) and its value, then BACK. A disabled options row is grayed, with the reason in its value column. Built by <see cref="MenuRenderer"/>; render thread only.
/// </summary>
internal sealed class SettingsPageRenderer(UIRenderer ui)
{
    internal void Draw(SettingsMenuView view)
    {
        var screen = ui.ScreenSize;
        ui.Bevel.Panel(SettingsLayout.Panel(screen));
        ui.Bevel.Heading("SETTINGS", screen.X * 0.5f, SettingsLayout.TitleTop(screen), HeaderIcons.Settings);

        for (var tab = 0; tab < SettingsRows.Tabs.Length; tab++)
            ui.Bevel.Chip(SettingsLayout.TabRect(tab, screen), SettingsRows.Tabs[tab].Name.ToUpperInvariant(), tab == view.Tab);

        foreach (var column in SettingsRows.Tabs[view.Tab].Columns)
        foreach (var section in column)
            DrawSection(section, view, screen);

        ui.Bevel.Button(new UiRect(SettingsLayout.BackCenter(screen), SettingsLayout.BackSize), "BACK", true,
            SlotBorderColor);
        if (view.Prompt is { } prompt) DrawPrompt(prompt, screen);
    }

    // The restart popup, over the dimmed page
    private void DrawPrompt(RestartPrompt prompt, Vector2 screen)
    {
        ui.DrawRect(screen * 0.5f, screen, Rgba.Gray(0f, 0.5f));
        var box = RestartPromptLayout.Box(screen);
        ui.Bevel.Dialog(box);
        ui.Bevel.Heading(prompt.Title, box.Center.X, box.Top + 28f);
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw(prompt.Message, RestartPromptLayout.MessageRect(screen), ui.CountScale, Rgba.White,
                TextAlign.Center, middle: true);
        if (prompt.CanRestart)
            ui.Bevel.Button(RestartPromptLayout.RestartButton(screen), RestartPrompt.RestartLabel, true, AccentAmber);
        ui.Bevel.Button(RestartPromptLayout.DismissButton(screen, prompt.CanRestart),
            prompt.CanRestart ? RestartPrompt.LaterLabel : RestartPrompt.OkLabel, true, SlotBorderColor);
    }

    // A section's card: its name in stencil paint over its rows
    private void DrawSection(string section, SettingsMenuView view, Vector2 screen)
    {
        var card = SettingsLayout.SectionRect(section, screen);
        ui.Bevel.Card(card);
        ui.Bevel.SectionHeader(section.ToUpperInvariant(), card.Left + Space.Lg, card.Top + SettingsLayout.SectionHeader * 0.5f,
            HeaderIcons.Sections.GetValueOrDefault(section));

        using var _ = ui.UseFont(UiFont.Body);
        foreach (var row in SettingsRows.RowsInSection(section))
            DrawRow(row, view, screen);
    }

    private void DrawRow(int row, SettingsMenuView view, Vector2 screen)
    {
        var def = SettingsRows.All[row];
        var rect = SettingsLayout.RowRect(row, screen);
        var disabled = (def as OptionsRow)?.Disabled?.Invoke();
        if (disabled == null && ui.IsHovered(rect.Center, rect.Size))
            ui.DrawRect(rect.Center, rect.Size, new Rgba(255, 255, 255, 14));
        var label = ui.FitLine(def.Label, ui.CountScale, SettingsLayout.LabelWidth);
        ui.DrawTextCenteredY(label.Text, SettingsLayout.LabelLeft(row, screen), rect.Center.Y, label.Scale,
            disabled == null ? Rgba.White : TextDim);

        switch (def)
        {
            case ToggleRow toggle:
                DrawSwitch(SettingsLayout.SwitchRect(row, screen), toggle.Get());
                DrawValue(row, screen, SettingsRows.FormatValue(def));
                break;
            case SliderRow slider:
                DrawSlider(row, screen, slider, view.DragRow == row);
                DrawValue(row, screen, SettingsRows.FormatValue(def));
                break;
            case ButtonRow button:
                ui.Bevel.Button(SettingsLayout.ButtonRect(row, screen), button.Text, true, SlotBorderColor);
                DrawValue(row, screen, SettingsRows.FormatValue(def));
                break;
            case OptionsRow when disabled != null:
                // The Resolution row names the size the window has instead of the one picked for Windowed
                DrawOptions(row, screen, ReferenceEquals(def, SettingsRows.ResolutionRow)
                    ? $"{ui.FramebufferSize.X:0}x{ui.FramebufferSize.Y:0}"
                    : SettingsRows.FormatValue(def), enabled: false);
                DrawValue(row, screen, disabled);
                break;
            case OptionsRow:
                // The GUI Scale row names the effective scale (this frame's Begin scale) while capped.
                var value = ReferenceEquals(def, SettingsRows.GuiScaleRow)
                    ? UiCanvas.ScaleLabel(GameSettings.RequestedGuiScale, ui.Scale)
                    : SettingsRows.FormatValue(def);
                DrawOptions(row, screen, value);
                break;
        }
    }

    // A switch: a sunken track with a raised knob, at the left while off and the right (gold) while on
    private void DrawSwitch(UiRect track, bool on)
    {
        ui.Bevel.Draw(track, on ? Bevels.ChipOn with { Light = new Rgba(84, 60, 20), Dark = new Rgba(246, 208, 118) }
            : Bevels.Inset);
        var knob = new Vector2(track.Size.Y - 4f);
        var x = on ? track.Right - 2f - knob.X * 0.5f : track.Left + 2f + knob.X * 0.5f;
        ui.Bevel.Draw(new UiRect(new Vector2(x, track.Center.Y), knob), Bevels.Chip);
    }

    // A slider: the sunken track, its amber fill up to the value and a knob there (white while dragged)
    private void DrawSlider(int row, Vector2 screen, SliderRow def, bool active)
    {
        var fraction = MathUtils.Clamp01((def.Get() - def.Min) / (def.Max - def.Min));
        ui.Bevel.Slider(SettingsLayout.TrackRect(row, screen), fraction, SettingsLayout.KnobSize, active);
    }

    // An options row: the previous and next arrows at the control's ends and the value between them, all chalky and dim
    // while it is disabled
    private void DrawOptions(int row, Vector2 screen, string value, bool enabled = true)
    {
        var (previous, next) = SettingsLayout.ArrowRects(row, screen);
        DrawArrow(previous, "<", enabled);
        DrawArrow(next, ">", enabled);
        var control = SettingsLayout.ControlRect(row, screen);
        var fitted = ui.FitLine(value, ui.CountScale, control.Size.X - 2f * (SettingsLayout.ArrowSize + Space.Sm));
        ui.DrawTextMiddle(fitted.Text, control.Center, fitted.Scale, enabled ? Rgba.White : TextDim);
    }

    private void DrawArrow(UiRect rect, string label, bool enabled)
    {
        if (enabled) ui.Bevel.Chip(rect, label, false);
        else ui.Bevel.Button(rect, label, false, SlotBorderColor);
    }

    private void DrawValue(int row, Vector2 screen, string text)
    {
        var fitted = ui.FitLine(text, ui.CountScale, SettingsLayout.ValueWidth);
        var width = ui.TextWidth(fitted.Text, fitted.Scale);
        ui.DrawTextCenteredY(fitted.Text, SettingsLayout.ValueRight(row, screen) - width,
            SettingsLayout.RowRect(row, screen).Center.Y, fitted.Scale, TextDim);
    }
}
