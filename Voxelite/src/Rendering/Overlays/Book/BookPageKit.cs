using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// What every page of the open book is written with: the ink and paper of the held book's sprite, headings, wrapped text
/// and framed buttons. Shared by the Codex Arcana's own pages (<see cref="BookMenuRenderer"/>) and the guide's
/// (<see cref="GuidePageRenderer"/>). Render thread only.
/// </summary>
internal sealed class BookPageKit(UIRenderer ui)
{
    public const float HeadPx = 24f;
    public const float BodyPx = 16f;
    public const float SmallPx = 13f;

    // How far a wrapped line stands under the one above it, past its own height
    private const float Leading = 7f;

    // The held book's colors, which are the sprite's (tools/generate-codex-arcana-art.py)
    public static readonly Rgba Ink = new(0x44, 0x29, 0x23);
    public static readonly Rgba Faded = new(0x8A, 0x4E, 0x3A);
    public static readonly Rgba Mark = new(0x90, 0x39, 0xB2);
    public static readonly Rgba Paper = new(0xE0, 0xD6, 0xBA);
    public static readonly Rgba PaperShade = new(0xC2, 0xBC, 0xAB);

    private readonly Dictionary<(string Text, int Width, int Px), string[]> _wrapped = new();
    private readonly List<string> _wrapScratch = [];

    /// <summary>The text scale of a letter height in canvas units.</summary>
    public float Px(float px) => ui.CountScale * px / TextSize.Body;

    /// <summary>A page's heading, at its top left.</summary>
    public void Heading(string text, UiRect page) => Heading(text, page.Left, page.Top, page.Size.X);

    /// <summary>A heading fitted to <paramref name="width"/>.</summary>
    public void Heading(string text, float left, float top, float width)
    {
        using var _ = ui.UseFont(UiFont.Display);
        var line = ui.FitLine(text, Px(HeadPx), width);
        ui.DrawText(line.Text, new Vector2(left, top), line.Scale, Ink);
    }

    /// <summary>One line fitted to <paramref name="width"/>, its middle at <paramref name="centerY"/>.</summary>
    public void Line(string text, float left, float centerY, float width, float px, Rgba color)
    {
        using var _ = ui.UseFont(UiFont.Body);
        var line = ui.FitLine(text, Px(px), width);
        ui.DrawTextCenteredY(line.Text, left, centerY, line.Scale, color);
    }

    /// <summary>Body text wrapped to a width; returns the y below its last line.</summary>
    public float Wrapped(string text, float left, float top, float width, float px, Rgba color)
    {
        using var _ = ui.UseFont(UiFont.Body);
        foreach (var line in LinesOf(text, width, px))
        {
            ui.DrawText(line, new Vector2(left, top), Px(px), color);
            top += px + Leading;
        }
        return top;
    }

    /// <summary>How high <see cref="Wrapped"/> writes a text.</summary>
    public float HeightOf(string text, float width, float px)
    {
        using var _ = ui.UseFont(UiFont.Body);
        return LinesOf(text, width, px).Length * (px + Leading);
    }

    /// <summary>A framed paper button.</summary>
    public void Button(UiRect rect, string text, float texel)
    {
        ui.DrawRect(rect.Center, rect.Size, ui.IsHovered(rect.Center, rect.Size) ? Mark : Ink);
        ui.DrawRect(rect.Center, rect.Size - new Vector2(2f * texel), Paper);
        using var _ = ui.UseFont(UiFont.Display);
        var line = ui.FitLine(text, Px(BodyPx), rect.Size.X - 6f * texel);
        ui.DrawTextMiddle(line.Text, rect.Center - new Vector2(0f, 2f), line.Scale, Ink);
    }

    // The text's lines at a width, with the body font in use (which the measure reads)
    private string[] LinesOf(string text, float width, float px)
    {
        var key = (text, (int)width, (int)px);
        if (_wrapped.TryGetValue(key, out var lines)) return lines;
        if (_wrapped.Count > 256) _wrapped.Clear();
        _wrapScratch.Clear();
        var scale = Px(px);
        TextWrap.Wrap(text, width, line => ui.MeasureTextWidth(line.ToString(), scale), _wrapScratch);
        return _wrapped[key] = [.. _wrapScratch];
    }
}
