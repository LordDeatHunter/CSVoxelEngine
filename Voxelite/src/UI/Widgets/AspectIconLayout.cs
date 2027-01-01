using System;
using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// How large an aspect's icon (<see cref="Texels"/> square) is drawn in the room a page gives it, GL-free: a whole number
/// of window pixels to each texel, or the exact half where not even one fits, laid on whole pixels, so no row or column
/// of the drawing is ever dropped or doubled whatever the GUI scale.
/// </summary>
internal static class AspectIconLayout
{
    /// <summary>The side of an icon file.</summary>
    public const int Texels = 32;

    /// <summary>The side of the half-size picture (<see cref="Place"/> with no room for a whole one).</summary>
    public const int HalfTexels = Texels / 2;

    // The outermost texels are empty or a tip of the drawing, so a room this many texels wide holds an icon
    private const float NeededTexels = 26f;

    /// <summary>The side in window pixels of an icon given <paramref name="room"/> window pixels.</summary>
    public static int PixelsFor(float room)
    {
        var whole = (int)MathF.Floor(room / NeededTexels + 1e-3f);
        return whole > 0 ? whole * Texels : HalfTexels;
    }

    /// <summary>The canvas rect of an icon centered on <paramref name="center"/> in a square of <paramref name="room"/>
    /// canvas units, at <paramref name="pixelScale"/> window pixels per canvas unit.</summary>
    public static UiRect Place(Vector2 center, float room, float pixelScale)
    {
        var side = PixelsFor(room * pixelScale);
        var corner = center * pixelScale - new Vector2(side * 0.5f);
        var onPixels = new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y));
        return UiRect.FromTopLeft(onPixels / pixelScale, new Vector2(side / pixelScale));
    }

    /// <summary>Whether an icon <paramref name="side"/> canvas units wide shows the half-size picture.</summary>
    public static bool IsHalf(float side, float pixelScale) => side * pixelScale < Texels - 0.5f;
}
