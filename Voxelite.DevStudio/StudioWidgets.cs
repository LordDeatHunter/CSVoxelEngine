using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The draw primitives every DevStudio page shares, all of them the game's own look (<see cref="UiTheme"/>, the pixel
/// bevel): plate buttons and lamp chips, sunken grid slots, sliders, and text in the two UI faces that follows the
/// game's overflow rule (a line shrinks, then cuts; a paragraph wraps). Render thread only.
/// </summary>
internal static class StudioWidgets
{
    /// <summary>A slider's row: its label and value on one line over the track.</summary>
    internal const float SliderRowH = 38f;
    private const float TrackH = 10f;
    // How far above the row's bottom the track's center sits, leaving the knob its overhang
    private const float TrackInset = 11f;
    private static readonly Vector2 Knob = new(8f, 20f);

    /// <summary>An action button, or a polished plate while it is <paramref name="active"/> (a toggle that is on).
    /// The studio's panels are dense, so every button and chip is lettered in the body face.</summary>
    internal static void Button(UIRenderer ui, UiRect rect, string label, bool enabled, bool active)
    {
        if (active) Chip(ui, rect, label, true);
        else ui.Bevel.Button(rect, label, enabled, SlotBorderColor, UiFont.Body);
    }

    /// <summary>A tab, a filter or one of a group of modes: lamp glass while <paramref name="on"/>.</summary>
    internal static void Chip(UIRenderer ui, UiRect rect, string label, bool on) =>
        ui.Bevel.Chip(rect, label, on, UiFont.Body);

    /// <summary>A grid slot: sunken, lit under the pointer, ringed in amber when picked.</summary>
    internal static void Slot(UIRenderer ui, UiRect rect, bool selected) =>
        ui.Bevel.Tile(rect, selected ? AccentAmber : null, ui.IsHovered(rect.Center, rect.Size));

    /// <summary>Puts <paramref name="slider"/> in a row of <see cref="SliderRowH"/> from <paramref name="topLeft"/>.</summary>
    internal static void Place(DebugSlider slider, Vector2 topLeft, float width)
    {
        slider.Row = UiRect.FromTopLeft(topLeft, new Vector2(width, SliderRowH));
        slider.TrackCenter = new Vector2(topLeft.X + width * 0.5f, topLeft.Y + SliderRowH - TrackInset);
        slider.TrackSize = new Vector2(width, TrackH);
    }

    /// <summary>A placed slider: its label, its value at the right, and the track with its fill and knob.</summary>
    internal static void Slider(UIRenderer ui, DebugSlider slider)
    {
        var row = slider.Row;
        var textY = row.Top + TextSize.Body * 0.5f + 1f;
        using (ui.UseFont(UiFont.Body))
        {
            var value = slider.Formatted;
            var valueWidth = ui.TextWidth(value, ui.CountScale);
            ui.DrawTextCenteredY(value, row.Right - valueWidth, textY, ui.CountScale, TextDim);
            Body(ui, slider.Label, row.Left, textY, row.Size.X - valueWidth - Space.Sm, Paint);
        }
        var range = slider.Max - slider.Min;
        var fraction = range > 0f ? MathUtils.Clamp01((slider.Value - slider.Min) / range) : 0f;
        var track = new UiRect(slider.TrackCenter, slider.TrackSize);
        ui.Bevel.Slider(track, fraction, Knob, ui.PointerDown && ui.IsHovered(track.Center, new Vector2(track.Size.X, Knob.Y)));
    }

    /// <summary>A panel's title: one line at the head size in the look's paint, in the narrower body face when the display
    /// face would have to cut it.</summary>
    internal static void Title(UIRenderer ui, string text, float left, float centerY, float width) =>
        Line(ui, text, left, centerY, width, ui.HeadScale, UiFont.Display, Paint);

    /// <summary>One line of body text, shrunk and then cut to <paramref name="width"/>.</summary>
    internal static void Body(UIRenderer ui, string text, float left, float centerY, float width, Rgba color) =>
        Line(ui, text, left, centerY, width, ui.CountScale, UiFont.Body, color);

    /// <summary>A field's or a row's caption: dim body text.</summary>
    internal static void Caption(UIRenderer ui, string text, float left, float centerY, float width) =>
        Body(ui, text, left, centerY, width, TextDim);

    /// <summary>One line of body text centered in <paramref name="box"/>, shrunk and then cut to its width.</summary>
    internal static void BodyMiddle(UIRenderer ui, string text, UiRect box, Rgba color)
    {
        if (string.IsNullOrEmpty(text)) return;
        using var _ = ui.UseFont(UiFont.Body);
        var fitted = ui.FitLine(text, ui.CountScale, box.Size.X);
        ui.DrawTextMiddle(fitted.Text, box.Center, fitted.Scale, color);
    }

    /// <summary>The height <see cref="Paragraph"/> takes for <paramref name="text"/> wrapped to <paramref name="width"/>.</summary>
    internal static float ParagraphHeight(UIRenderer ui, string text, float width)
    {
        if (string.IsNullOrEmpty(text) || width <= 0f) return 0f;
        using var _ = ui.UseFont(UiFont.Body);
        return ui.TextBlocks.Measure(text, width, float.PositiveInfinity, ui.CountScale).Height;
    }

    /// <summary>Body text wrapped to <paramref name="width"/> from <paramref name="topLeft"/> down. Returns the height
    /// it took, so the caller lays the next thing out under it.</summary>
    internal static float Paragraph(UIRenderer ui, string text, Vector2 topLeft, float width, Rgba color)
    {
        var height = ParagraphHeight(ui, text, width);
        if (height <= 0f) return 0f;
        using var _ = ui.UseFont(UiFont.Body);
        // A hair of slack, so the fit of the measured box is not decided by a rounding error
        ui.TextBlocks.Draw(text, UiRect.FromTopLeft(topLeft, new Vector2(width, height + 1f)), ui.CountScale, color);
        return height;
    }

    private static void Line(UIRenderer ui, string text, float left, float centerY, float width, float scale,
        UiFont font, Rgba color)
    {
        if (string.IsNullOrEmpty(text) || width <= 0f) return;
        using var _ = ui.UseFont(font);
        var fitted = ui.FitLine(text, scale, width);
        if (fitted.Truncated && font == UiFont.Display)
        {
            ui.TextFont = UiFont.Body;
            fitted = ui.FitLine(text, scale, width);
        }
        ui.DrawTextCenteredY(fitted.Text, left, centerY, fitted.Scale, color);
    }
}
