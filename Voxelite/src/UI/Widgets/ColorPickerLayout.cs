using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// Where a color picker's parts are, GL-free: the saturation and brightness square, the hue strip under it, the before and
/// after swatches beside the hex field, and rows of <paramref name="Presets"/> swatches. The square takes whatever height of
/// <paramref name="Bounds"/> the rest leaves. The drawing and the hit test both read it.
/// </summary>
public readonly record struct ColorPickerLayout(UiRect Bounds, int Presets)
{
    public const int PresetColumns = 9;
    public const float PresetGap = 6f;
    private const float Gap = 14f;
    private const float HueHeight = 28f;
    private const float FieldHeight = 48f;
    private const float SwatchWidth = 58f;

    private int PresetRows => (Presets + PresetColumns - 1) / PresetColumns;

    /// <summary>The side of a preset's swatch.</summary>
    public float PresetSize => (Bounds.Size.X - (PresetColumns - 1) * PresetGap) / PresetColumns;

    private float PresetsHeight => PresetRows == 0 ? 0f : PresetRows * (PresetSize + PresetGap) - PresetGap + Gap;

    public UiRect Square => UiRect.FromTopLeft(new Vector2(Bounds.Left, Bounds.Top),
        new Vector2(Bounds.Size.X, Bounds.Size.Y - PresetsHeight - FieldHeight - HueHeight - 2f * Gap));

    public UiRect Hue => UiRect.FromTopLeft(new Vector2(Bounds.Left, Square.Bottom + Gap), new Vector2(Bounds.Size.X, HueHeight));

    /// <summary>The swatch of the color as it was.</summary>
    public UiRect Before => UiRect.FromTopLeft(new Vector2(Bounds.Left, Hue.Bottom + Gap), new Vector2(SwatchWidth, FieldHeight));

    /// <summary>The swatch of the color as it is, against the one before it.</summary>
    public UiRect After => UiRect.FromTopLeft(new Vector2(Before.Right, Before.Top), Before.Size);

    public UiRect Hex => UiRect.FromTopLeft(new Vector2(After.Right + Gap, Before.Top),
        new Vector2(Bounds.Right - After.Right - Gap, FieldHeight));

    public UiRect Preset(int index) => UiRect.FromTopLeft(
        new Vector2(Bounds.Left + index % PresetColumns * (PresetSize + PresetGap),
            Hex.Bottom + Gap + index / PresetColumns * (PresetSize + PresetGap)), new Vector2(PresetSize));

    /// <summary>What <paramref name="point"/> is on, with a preset's index (-1 for anything else).</summary>
    public (ColorPickerPart Part, int Preset) PartAt(Vector2 point)
    {
        if (Square.Contains(point)) return (ColorPickerPart.Square, -1);
        if (Hue.Contains(point)) return (ColorPickerPart.Hue, -1);
        if (Before.Contains(point)) return (ColorPickerPart.Before, -1);
        if (Hex.Contains(point)) return (ColorPickerPart.Hex, -1);
        for (var i = 0; i < Presets; i++)
            if (Preset(i).Contains(point)) return (ColorPickerPart.Preset, i);
        return (ColorPickerPart.None, -1);
    }

    /// <summary>The saturation and brightness at <paramref name="point"/>, its nearest edge's outside the square.</summary>
    public (float S, float V) ShadeAt(Vector2 point) =>
        (MathUtils.Clamp01((point.X - Square.Left) / Square.Size.X), 1f - MathUtils.Clamp01((point.Y - Square.Top) / Square.Size.Y));

    /// <summary>The hue at <paramref name="point"/>, the nearest end's outside the strip.</summary>
    public float HueAt(Vector2 point) => MathUtils.Clamp01((point.X - Hue.Left) / Hue.Size.X);

    /// <summary>Where the square's handle sits for <paramref name="color"/>.</summary>
    public Vector2 HandleOf(Hsv color) =>
        new(Square.Left + color.S * Square.Size.X, Square.Bottom - color.V * Square.Size.Y);

    /// <summary>The x of the hue strip's handle for <paramref name="color"/>.</summary>
    public float HueHandleX(Hsv color) => Hue.Left + color.H * Hue.Size.X;
}
