using System;
using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// The geometry the arcane tables' screens share, GL-free: a table art of <paramref name="Width"/> by
/// <paramref name="Height"/> texels drawn at a whole number of canvas units per texel, centered under its CLOSE tab, and
/// rects given in its texels, so a screen keeps its proportions at every window size and UI scale.
/// </summary>
internal readonly record struct TableArtLayout(int Width, int Height)
{
    private const float TabHeight = 18f;
    private const float Margin = 8f;

    /// <summary>Canvas units per art texel: the largest whole number at which the table and its tab fit.</summary>
    public float Scale(Vector2 canvas) => Math.Clamp(MathF.Floor(MathF.Min(
        canvas.X / (Width + 2f * Margin), canvas.Y / (Height + TabHeight + 2f * Margin))), 1f, 8f);

    /// <summary>The table, centered under its tab.</summary>
    public UiRect Table(Vector2 canvas)
    {
        var scale = Scale(canvas);
        return new UiRect(canvas * 0.5f + new Vector2(0f, TabHeight * 0.5f * scale), new Vector2(Width, Height) * scale);
    }

    /// <summary>The rect of the art's texels <paramref name="x"/>, <paramref name="y"/> (top left) and size.</summary>
    public UiRect Texels(Vector2 canvas, float x, float y, float width, float height) =>
        UiRect.FromTopLeft(Point(canvas, x, y), new Vector2(width, height) * Scale(canvas));

    /// <summary>The canvas point of an art texel.</summary>
    public Vector2 Point(Vector2 canvas, float x, float y)
    {
        var table = Table(canvas);
        return new Vector2(table.Left, table.Top) + new Vector2(x, y) * Scale(canvas);
    }

    /// <summary>The CLOSE tab on the table's top edge.</summary>
    public UiRect Close(Vector2 canvas) => Texels(canvas, Width - 16f - 64f, -TabHeight + 3f, 64f, TabHeight);
}
