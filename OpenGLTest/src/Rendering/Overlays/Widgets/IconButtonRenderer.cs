using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws small square buttons that carry a flat one-color glyph (<see cref="ButtonIcon"/>) instead of a label: the inline
/// button's hover and pressed looks, the glyph in the caller's color (white under the pointer) and, once the page is
/// drawn, the hovered one's tooltip (<see cref="DrawTooltip"/>). Owns the glyph textures. Render thread only.
/// </summary>
internal sealed class IconButtonRenderer : IDisposable
{
    // The glyph's share of the button's height
    private const float GlyphShare = 0.62f;

    private static readonly Dictionary<int, Rgba> NoColors = [];

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint[] _glyphs;
    private string? _tooltip;

    internal IconButtonRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _glyphs =
        [
            TextureLoader.LoadFromFile(gl, "assets/textures/ui/icons/pencil.png"),
            TextureLoader.LoadFromFile(gl, "assets/textures/ui/icons/cross.png"),
            TextureLoader.LoadFromFile(gl, "assets/textures/ui/icons/share.png"),
            TextureLoader.LoadFromFile(gl, "assets/textures/ui/icons/list.png"),
            TextureLoader.LoadFromFile(gl, "assets/textures/ui/icons/grid.png"),
        ];
    }

    /// <summary>One button filling <paramref name="rect"/>, its glyph in <paramref name="color"/>;
    /// <paramref name="accent"/> tints the face (an armed delete). Hovered, it asks for <paramref name="tooltip"/>.</summary>
    internal void Draw(UiRect rect, ButtonIcon icon, Rgba color, string tooltip, Rgba accent = default)
    {
        var face = _ui.Bevel.InlineButton(rect, accent);
        var hovered = _ui.IsHovered(rect.Center, rect.Size);
        if (hovered) _tooltip = tooltip;
        _ui.DrawTexture(face.Center, new Vector2(MathF.Round(rect.Size.Y * GlyphShare)), _glyphs[(int)icon],
            hovered ? Rgba.Lerp(color, Rgba.White, 0.5f) : color);
    }

    /// <summary>One choice of a small switch filling <paramref name="rect"/>: a chip lit while <paramref name="on"/>, its glyph
    /// lettered like a chip's label. Hovered, it asks for <paramref name="tooltip"/>.</summary>
    internal void DrawChoice(UiRect rect, ButtonIcon icon, bool on, string tooltip)
    {
        // The lit one has nothing to offer the pointer, and the hover's enamel would swallow its dark glyph
        if (on) _ui.Bevel.Draw(rect, UiTheme.Bevels.ChipOn);
        else _ui.Bevel.Chip(rect, "", on: false);
        if (_ui.IsHovered(rect.Center, rect.Size)) _tooltip = tooltip;
        _ui.DrawTexture(rect.Center, new Vector2(MathF.Round(rect.Size.Y * GlyphShare)), _glyphs[(int)icon],
            on ? UiTheme.LampInk : UiTheme.Paint);
    }

    /// <summary>The tooltip of the button hovered since the last call, beside the pointer and over everything drawn so
    /// far; a page with icon buttons calls it last.</summary>
    internal void DrawTooltip(float time)
    {
        if (_tooltip is { } text && _ui.Pointer is { } pointer)
            _ui.Hud.DrawTooltip(pointer, [text], NoColors, Rarity.Common, time);
        _tooltip = null;
    }

    public void Dispose()
    {
        foreach (var glyph in _glyphs) _gl.DeleteTexture(glyph);
    }
}
