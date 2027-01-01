using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// What the arcane tables' screens (<see cref="CircleScreenRenderer"/>, <see cref="OrbTableScreenRenderer"/>) draw with:
/// the spell table's palette, the table art under its CLOSE tab, paper buttons, orbs, rings, the line under the
/// pointer and wrapped text, everything in whole art texels. Each screen owns one. Render thread only.
/// </summary>
internal sealed class ArcaneScreenKit(UIRenderer ui)
{
    internal const float TitlePx = 26f;
    internal const float BodyPx = 18f;
    internal const float SmallPx = 15f;

    /// <summary>The side of an orb as drawn, in texels: an orb item's own sprite size.</summary>
    internal const float OrbTexels = 32f;

    /// <summary>The room an aspect's icon has in a small well or beside a line of text, in texels.</summary>
    internal const float IconTexels = 16f;

    // The spell table's slate and brass and the Codex Arcana's paper and ink (tools/generate-circle-screen-art.py)
    internal static readonly Rgba SlateDark = new(34, 36, 49);
    internal static readonly Rgba SlateLight = new(115, 122, 146);
    internal static readonly Rgba Brass = new(158, 120, 82);
    internal static readonly Rgba BrassLight = new(202, 168, 117);
    internal static readonly Rgba TealLight = new(141, 190, 180);
    internal static readonly Rgba Paper = new(0xE0, 0xD6, 0xBA);
    internal static readonly Rgba PaperShade = new(0xC2, 0xBC, 0xAB);
    internal static readonly Rgba Ink = new(0x44, 0x29, 0x23);
    internal static readonly Rgba Faded = new(0x8A, 0x4E, 0x3A);
    internal static readonly Rgba Mark = new(0x90, 0x39, 0xB2);
    internal static readonly Rgba Lack = new(0xA8, 0x2E, 0x2A);
    internal static readonly Rgba Dull = new(96, 98, 112);
    internal static readonly Rgba Broken = new(150, 154, 170);
    internal static readonly Rgba LackBright = new(0xE4, 0x4B, 0x3C);
    internal static readonly Rgba Dim = new(0, 0, 0, 130);

    private readonly UIRenderer _ui = ui;
    private readonly Dictionary<(string Text, int Width, int Px), string[]> _wrapped = new();
    private readonly List<string> _wrapScratch = [];
    private readonly Dictionary<int, string> _numbers = new();
    private float _scale = 1f;

    /// <summary>Canvas units per art texel this frame.</summary>
    internal float Scale => _scale;

    /// <summary>Begins a frame: the world dimmed, the CLOSE tab and the table art over it.</summary>
    internal void Begin(float scale, UiRect table, uint art, UiRect close)
    {
        _scale = scale;
        _ui.DrawRect(_ui.ScreenCenter, _ui.ScreenSize, Dim);
        _ui.ClearDepthForOverlay();
        DrawCloseTab(close);
        _ui.DrawTexture(table.Center, table.Size, art);
    }

    /// <summary>A paper button; <paramref name="urgent"/> frames it red.</summary>
    internal void DrawButton(UiRect rect, string label, bool enabled, bool urgent)
    {
        var hovered = enabled && _ui.IsHovered(rect.Center, rect.Size);
        _ui.DrawRect(rect.Center, rect.Size, urgent ? Lack : hovered ? Mark : enabled ? Ink : Faded);
        _ui.DrawRect(rect.Center, rect.Size - new Vector2(4f * _scale), enabled ? Paper : PaperShade);
        using var _ = _ui.UseFont(UiFont.Display);
        var line = _ui.FitLine(label, Px(BodyPx), rect.Size.X - 8f * _scale);
        _ui.DrawTextMiddle(line.Text, rect.Center - new Vector2(0f, _scale * 0.5f), line.Scale, enabled ? Ink : Faded);
    }

    private void DrawCloseTab(UiRect rect)
    {
        _ui.DrawRect(rect.Center, rect.Size, SlateDark);
        _ui.DrawRect(rect.Center + new Vector2(0f, _scale), rect.Size - new Vector2(4f * _scale, 2f * _scale),
            _ui.IsHovered(rect.Center, rect.Size) ? BrassLight : Brass);
        using var _ = _ui.UseFont(UiFont.Display);
        _ui.DrawTextMiddle("CLOSE", rect.Center, Px(BodyPx), SlateDark);
    }

    /// <summary>A line of text in a small plate beside the pointer.</summary>
    internal void DrawTip(string text, Vector2 pointer)
    {
        using var _ = _ui.UseFont(UiFont.Body);
        var scale = Px(BodyPx);
        var size = new Vector2(_ui.MeasureTextWidth(text, scale) + 8f * _scale, 10f * _scale);
        var center = pointer + new Vector2(size.X * 0.5f + 6f * _scale, -8f * _scale);
        center.X = MathF.Min(center.X, _ui.ScreenSize.X - size.X * 0.5f - 2f * _scale);
        _ui.DrawRect(center, size + new Vector2(2f * _scale), Brass);
        _ui.DrawRect(center, size, SlateDark);
        _ui.DrawTextMiddle(text, center, scale, Paper);
    }

    /// <summary>An orb as its item's own sprite, one texel to an art texel.</summary>
    internal void DrawOrb(ArcanaOrb orb, Vector2 center, Rgba tint, float time)
    {
        var size = OrbTexels * _scale;
        if (InventoryOrbLedger.IdOf(OrbItem.Filled(orb)) is { } id)
            _ui.DrawIdIcon(Snap(center), size, id, 0f, time, tint);
        else
            _ui.AspectIcons.Draw(orb.Aspect, Snap(center), IconTexels * _scale, tint);
    }

    internal void Dot(Vector2 at, float texels, Rgba color) => _ui.DrawRect(Snap(at), new Vector2(texels * _scale), color);

    internal void Ring(Vector2 center, float radiusTexels, int dots, Rgba color, float texels)
    {
        for (var i = 0; i < dots; i++) RingDot(center, radiusTexels, dots, i, color, texels);
    }

    internal void RingDot(Vector2 center, float radiusTexels, int dots, int index, Rgba color, float texels)
    {
        var angle = index * MathF.Tau / dots;
        Dot(center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * (radiusTexels * _scale), texels, color);
    }

    /// <summary>A round band of whole texels, <paramref name="radius"/> out from <paramref name="center"/> and
    /// <paramref name="thickness"/> wide (as wide as the radius, a disc). It is laid out from the center itself, a corner
    /// between texels as a round well's is, so it follows the well's own pixels.</summary>
    internal void Circle(Vector2 center, int radius, int thickness, Rgba color)
    {
        for (var row = 0; row < radius; row++)
        {
            var outer = HalfWidth(radius, row);
            var inner = HalfWidth(radius - thickness, row);
            foreach (var y in (ReadOnlySpan<float>)[row + 0.5f, -row - 0.5f])
            {
                if (inner == 0)
                {
                    _ui.DrawRect(center + new Vector2(0f, y) * _scale, new Vector2(outer * 2f, 1f) * _scale, color);
                    continue;
                }
                var middle = (outer + inner) * 0.5f;
                var size = new Vector2(outer - inner, 1f) * _scale;
                _ui.DrawRect(center + new Vector2(-middle, y) * _scale, size, color);
                _ui.DrawRect(center + new Vector2(middle, y) * _scale, size, color);
            }
        }
    }

    // How many texels a circle reaches to either side in a row of texels off its middle; 0 past its edge
    private static int HalfWidth(int radius, int row)
    {
        var off = row + 0.5f;
        return off < radius ? (int)MathF.Round(MathF.Sqrt(radius * radius - off * off)) : 0;
    }

    internal Vector2 Snap(Vector2 point) => new(MathF.Round(point.X / _scale) * _scale, MathF.Round(point.Y / _scale) * _scale);

    internal static Rgba ColorOf(ArcanaAspect aspect) => Rgba.FromFloat(aspect.ColorSrgb.X, aspect.ColorSrgb.Y, aspect.ColorSrgb.Z);

    /// <summary>A color's light: halfway to white, never white itself.</summary>
    internal static Rgba Pale(Rgba color) => Rgba.Lerp(color, Rgba.White, 0.55f);

    /// <summary>The draw scale of a text size, given for the reference three canvas units per texel and growing with the
    /// art.</summary>
    internal float Px(float px) => _ui.CountScale * px / TextSize.Body * (_scale / 3f);

    internal string Number(int value)
    {
        if (!_numbers.TryGetValue(value, out var text)) _numbers[value] = text = value.ToString();
        return text;
    }

    private string[] Lines(string text, float width, float px)
    {
        var key = (text, (int)width, (int)px);
        if (_wrapped.TryGetValue(key, out var lines)) return lines;
        if (_wrapped.Count > 256) _wrapped.Clear();
        _wrapScratch.Clear();
        using (_ui.UseFont(FontFor(px)))
        {
            var scale = Px(px);
            TextWrap.Wrap(text, width, line => _ui.MeasureTextWidth(line.ToString(), scale), _wrapScratch);
        }
        return _wrapped[key] = [.. _wrapScratch];
    }

    internal float MeasureWrapped(string text, float width, float px) => Lines(text, width, px).Length * LineHeight(px);

    // One wrapped line's height; the display font's tall letters need more air between lines
    private float LineHeight(float px) => (px + (px >= TitlePx ? 13f : 6f)) * (_scale / 3f);

    // The title size is set in the display font, everything smaller in the body font
    private static UiFont FontFor(float px) => px >= TitlePx ? UiFont.Display : UiFont.Body;

    /// <summary>Text wrapped to a width; returns the y below its last line.</summary>
    internal float Wrapped(string text, float left, float top, float width, float px, Rgba color)
    {
        var lines = Lines(text, width, px);
        using var _ = _ui.UseFont(FontFor(px));
        var scale = Px(px);
        foreach (var line in lines)
        {
            _ui.DrawText(line, new Vector2(left, top), scale, color);
            top += LineHeight(px);
        }
        return top;
    }
}
