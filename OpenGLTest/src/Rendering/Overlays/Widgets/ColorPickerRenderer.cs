using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws a color picker (<see cref="ColorPickerState"/>) where its <see cref="ColorPickerLayout"/> puts it: the saturation
/// and brightness square, the hue strip, the before and after swatches, the hex field (ringed in red while its text is no
/// color) and the preset swatches. The gradients are one quad that fades from opaque to clear, laid over plain rectangles.
/// Render thread only.
/// </summary>
internal sealed class ColorPickerRenderer(GL gl, UIRenderer ui) : IDisposable
{
    private const string HexPlaceholder = "#RRGGBB";
    private const int HueSteps = 6;
    private const float Rim = 2f;
    private const float HandleSize = 20f;
    private const float HueHandleWidth = 14f;
    private const float HueHandleOverhang = 4f;

    // White, opaque at the left edge and clear at the right
    private readonly Mesh _fade = BuildFade(gl);

    /// <summary>Draws the picker; <paramref name="before"/> is the color its before swatch brings back.</summary>
    internal void Draw(in ColorPickerLayout layout, ColorPickerState state, Rgba before, IReadOnlyList<Rgba> presets,
        bool hexFocused, float time)
    {
        DrawSquare(layout, state);
        DrawHue(layout, state);
        DrawSwatch(layout.Before, before, picked: false);
        DrawSwatch(layout.After, state.Color, picked: false, hovers: false);
        ui.InputFields.Draw(layout.Hex.Center, layout.Hex.Size, state.Hex, hexFocused, HexPlaceholder, time, !state.HexIsValid);
        for (var i = 0; i < presets.Count; i++) DrawSwatch(layout.Preset(i), presets[i], presets[i] == state.Color);
    }

    private void DrawSquare(in ColorPickerLayout layout, ColorPickerState state)
    {
        var square = layout.Square;
        DrawWell(square);
        ui.DrawRect(square.Center, square.Size, new Hsv(state.Handles.H, 1f, 1f).ToRgb());
        ui.DrawMesh(_fade, UIRenderer.RectTransform(square.Center, square.Size));
        // Turned a quarter, opaque along the bottom
        ui.DrawMesh(_fade, Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * UIRenderer.RectTransform(square.Center, square.Size), Rgba.Black);
        DrawHandle(new UiRect(layout.HandleOf(state.Handles), new Vector2(HandleSize)), state.Color);
    }

    private void DrawHue(in ColorPickerLayout layout, ColorPickerState state)
    {
        var strip = layout.Hue;
        DrawWell(strip);
        var size = new Vector2(strip.Size.X / HueSteps, strip.Size.Y);
        for (var i = 0; i < HueSteps; i++)
        {
            var step = UiRect.FromTopLeft(new Vector2(strip.Left + i * size.X, strip.Top), size);
            ui.DrawRect(step.Center, step.Size, new Hsv((i + 1f) / HueSteps, 1f, 1f).ToRgb());
            ui.DrawMesh(_fade, UIRenderer.RectTransform(step.Center, step.Size), new Hsv((float)i / HueSteps, 1f, 1f).ToRgb());
        }
        DrawHandle(new UiRect(new Vector2(layout.HueHandleX(state.Handles), strip.Center.Y),
            new Vector2(HueHandleWidth, strip.Size.Y + 2f * HueHandleOverhang)), new Hsv(state.Handles.H, 1f, 1f).ToRgb());
    }

    // The sunken rim around a gradient
    private void DrawWell(UiRect rect) => ui.Bevel.Inset(rect.Inset(-2f * Rim));

    // A square ring, black outside white, around the color under it
    private void DrawHandle(UiRect rect, Rgba color)
    {
        ui.DrawRect(rect.Center, rect.Size, Rgba.Black);
        ui.DrawRect(rect.Center, rect.Inset(Rim).Size, Rgba.White);
        ui.DrawRect(rect.Center, rect.Inset(2f * Rim).Size, color);
    }

    private void DrawSwatch(UiRect rect, Rgba color, bool picked, bool hovers = true)
    {
        var lit = hovers ? ui.Bevel.HoverEase(rect, ui.IsHovered(rect.Center, rect.Size)) : 0f;
        ui.Bevel.Draw(rect, Bevels.Chip with
        {
            FillTop = color,
            FillBottom = color,
            Light = Rgba.Lerp(Rgba.Lerp(color, Rgba.White, 0.3f), Rgba.White, lit),
            Dark = Rgba.Lerp(color, Rgba.Black, 0.4f),
            Outline = picked ? AccentAmber : Bevels.Chip.Outline,
            OutlinePixels = picked ? 2 : 1,
        });
    }

    private static Mesh BuildFade(GL gl)
    {
        var clear = Rgba.White with { A = 0 };
        Span<Vertex> vertices =
        [
            Corner(-0.5f, -0.5f, Rgba.White), Corner(-0.5f, 0.5f, Rgba.White), Corner(0.5f, 0.5f, clear), Corner(0.5f, -0.5f, clear),
        ];
        Span<ushort> indices = [0, 1, 2, 0, 2, 3];
        return new Mesh(gl, vertices, indices);

        static Vertex Corner(float x, float y, Rgba color) =>
            new(new Vector3(x, y, 0f), color.R, color.G, color.B, color.A, Vector2.Zero, 0);
    }

    public void Dispose() => _fade.Dispose();
}
