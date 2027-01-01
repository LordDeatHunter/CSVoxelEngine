using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// The one-line text field shared by the main menu, the inventory search and every other typed box: a sunken bevel
/// (<see cref="BevelRenderer.Field"/>), the text left-aligned in the body font, the placeholder dimmed while it is
/// empty, a selection band, and while focused a caret blinking twice a second on the window clock. A text wider than
/// the box scrolls to keep the caret in view. Built by <see cref="UIRenderer"/>; render thread only.
/// </summary>
internal sealed class InputFieldRenderer(UIRenderer ui)
{
    /// <summary>Draws <paramref name="field"/> in the box at <paramref name="center"/>/<paramref name="size"/>, in red while its
    /// text is <paramref name="invalid"/>.</summary>
    public void Draw(Vector2 center, Vector2 size, TextFieldState field, bool focused, string placeholder, float time,
        bool invalid = false)
    {
        var box = new TextBoxLayout(new UiRect(center, size));
        ui.Bevel.Field(new UiRect(center, size), focused, invalid);
        using var _ = ui.UseFont(UiFont.Body);
        var scale = ui.CountScale;
        var caretOn = focused && ((int)(time * 2f)) % 2 == 0;

        if (field.IsEmpty)
        {
            ui.DrawTextCenteredY(placeholder, box.TextLeft, box.CenterY, scale, TextDim);
            if (caretOn)
            {
                var emptyCaret = box.Caret(0f);
                ui.DrawRect(emptyCaret.Center, emptyCaret.Size, Rgba.White);
            }
            return;
        }

        // A field wider than its box scrolls to keep the caret in view; the visible slice is
        // what fits after the view start.
        var text = field.Text;
        var start = KeepCaretVisible(field, box.TextBudget);
        var end = text.Length;
        while (end > start + 1 && ui.TextWidth(text[start..end], scale) > box.TextBudget) end--;
        var shown = text[start..end];

        if (focused && field.HasSelection)
        {
            var from = Math.Clamp(field.SelectionStart, start, end);
            var to = Math.Clamp(field.SelectionEnd, start, end);
            if (to > from)
            {
                var x0 = box.TextLeft + ui.TextWidth(text[start..from], scale);
                var x1 = box.TextLeft + ui.TextWidth(text[start..to], scale);
                ui.DrawRect(new Vector2((x0 + x1) * 0.5f, box.CenterY), new Vector2(x1 - x0, TextBoxLayout.CaretHeight),
                    UIRenderer.Faded(AccentAmber, 0.45f));
            }
        }
        ui.DrawTextCenteredY(shown, box.TextLeft, box.CenterY, scale, invalid ? DangerRed : Rgba.White);

        if (!caretOn) return;
        var caretEnd = Math.Clamp(field.Caret, start, end);
        var caret = box.Caret(ui.TextWidth(text[start..caretEnd], scale));
        ui.DrawRect(caret.Center, caret.Size, Rgba.White);
    }

    /// <summary>
    /// The character boundary of <paramref name="field"/> nearest to the canvas x <paramref name="canvasX"/> when
    /// drawn in the box at <paramref name="center"/>/<paramref name="size"/> (the mouse's caret placement).
    /// </summary>
    public int CaretIndexAt(Vector2 center, Vector2 size, TextFieldState field, float canvasX)
    {
        using var _ = ui.UseFont(UiFont.Body);
        var local = canvasX - new TextBoxLayout(new UiRect(center, size)).TextLeft;
        var text = field.Text;
        var start = Math.Clamp(field.ViewStart, 0, text.Length);
        var best = start;
        var bestDistance = float.MaxValue;
        for (var i = start; i <= text.Length; i++)
        {
            var distance = MathF.Abs(ui.TextWidth(text[start..i], ui.CountScale) - local);
            if (distance >= bestDistance) break;
            best = i;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>
    /// Moves <see cref="TextFieldState.ViewStart"/> the least that keeps the caret inside
    /// <paramref name="budget"/> and shows as much text as fits after a delete; returns it.
    /// </summary>
    private int KeepCaretVisible(TextFieldState field, float budget)
    {
        var text = field.Text;
        var scale = ui.CountScale;
        var start = Math.Clamp(field.ViewStart, 0, field.Caret);
        while (start < field.Caret && ui.TextWidth(text[start..field.Caret], scale) > budget) start++;
        while (start > 0 && ui.TextWidth(text[(start - 1)..], scale) <= budget) start--;
        field.ViewStart = start;
        return start;
    }
}
