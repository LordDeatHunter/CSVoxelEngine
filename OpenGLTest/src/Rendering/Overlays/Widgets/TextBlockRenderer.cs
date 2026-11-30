using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Wrapped text in a box by the UI's overflow rule (<see cref="TextBlock"/>: wrap, shrink, cut last), in the current
/// font. <see cref="Measure"/> is for a layout that grows its box to its text; <see cref="Draw"/> draws into a fixed
/// box and returns what it decided, so a caller can show the full text in a tooltip when it was cut. Fitted blocks are
/// cached by text, box, scale and font, so an idle page allocates nothing. Built by <see cref="UIRenderer"/>; render
/// thread only.
/// </summary>
internal sealed class TextBlockRenderer(UIRenderer ui)
{
    private const int MaxCached = 512;

    private readonly Dictionary<(string Text, float Width, float Height, float Scale, UiFont Font), FittedBlock> _cache =
        new();

    /// <summary>The line step per unit of draw scale: <see cref="UiConfig.TextLineSpacing"/> cap heights.</summary>
    internal float LineHeightPerScale => TextSize.Body / ui.CountScale * UiConfig.TextLineSpacing;

    /// <summary>
    /// How <paramref name="text"/> fits <paramref name="width"/> by <paramref name="maxHeight"/>
    /// (<see cref="float.PositiveInfinity"/> for a box that grows to it) at <paramref name="scale"/>.
    /// </summary>
    internal FittedBlock Measure(string text, float width, float maxHeight, float scale)
    {
        var key = (text, width, maxHeight, scale, ui.TextFont);
        if (_cache.TryGetValue(key, out var fitted)) return fitted;
        if (_cache.Count >= MaxCached) _cache.Clear();
        fitted = ui.Font == null
            ? new FittedBlock([text], scale, LineHeightPerScale * scale, false)
            : TextBlock.Fit(text, width, maxHeight, scale, LineHeightPerScale, MeasureAt);
        _cache[key] = fitted;
        return fitted;
    }

    /// <summary>
    /// Draws <paramref name="text"/> fitted to <paramref name="box"/>, its lines aligned by <paramref name="align"/>
    /// and the block at the box's top (or centered in it when <paramref name="middle"/>).
    /// </summary>
    internal FittedBlock Draw(string text, UiRect box, float scale, Rgba color, TextAlign align = TextAlign.Left,
        bool middle = false)
    {
        var fitted = Measure(text, box.Size.X, box.Size.Y, scale);
        var top = middle ? box.Center.Y - fitted.Height * 0.5f : box.Top;
        for (var i = 0; i < fitted.Lines.Count; i++)
        {
            var line = fitted.Lines[i];
            var width = ui.TextWidth(line, fitted.Scale);
            var left = align switch
            {
                TextAlign.Center => box.Center.X - width * 0.5f,
                TextAlign.Right => box.Right - width,
                _ => box.Left,
            };
            ui.DrawTextCenteredY(line, left, top + (i + 0.5f) * fitted.LineHeight, fitted.Scale, color);
        }
        return fitted;
    }

    private float MeasureAt(ReadOnlySpan<char> text, float scale) => ui.Font!.MeasureSize(text, scale).X;
}
