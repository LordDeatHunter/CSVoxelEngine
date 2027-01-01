using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// The GL-free twin of <c>ui-fragment.glsl</c>'s pixel bevel (<c>uBevel</c> 1), the look of every panel, button, chip,
/// field and scrollbar: the box is cut into art pixels of <see cref="PixelSize"/> canvas units counted in from each
/// edge, so the outline, the light top-left band, the dark bottom-right band and the staircase corners stay crisp and
/// symmetric at any box size.
/// <c>p</c> is a point in the box in canvas units with y down. <see cref="For"/> packs exactly what
/// <c>BevelRenderer</c> uploads. Change the shader and this class together (shader-sync skill).
/// </summary>
public static class Bevel
{
    /// <summary>Canvas units per art pixel: kongtext's own pixel at the body text size.</summary>
    public const float PixelSize = 2f;

    /// <summary>The bevel's uniforms, one field per <c>uBevel*</c> vec4 of ui-fragment.glsl.</summary>
    /// <param name="Box">uBevelBox: (size x, size y, pixel size, chamfer pixels).</param>
    /// <param name="Shape">uBevelShape: (outline pixels, bevel pixels, 0, 0).</param>
    /// <param name="FillTop">uBevelFillTop, 0..1 straight alpha (as are the rest).</param>
    /// <param name="FillBottom">uBevelFillBottom.</param>
    /// <param name="Outline">uBevelOutline.</param>
    /// <param name="Light">uBevelLight.</param>
    /// <param name="Dark">uBevelDark.</param>
    public readonly record struct Inputs(Vector4 Box, Vector4 Shape, Vector4 FillTop, Vector4 FillBottom,
        Vector4 Outline, Vector4 Light, Vector4 Dark);

    /// <summary>The uniforms that draw <paramref name="style"/> over a box of <paramref name="size"/> canvas units.</summary>
    public static Inputs For(in BevelStyle style, Vector2 size) => new(
        new Vector4(size.X, size.Y, PixelSize, style.Chamfer),
        new Vector4(style.OutlinePixels, style.BevelPixels, 0f, 0f),
        style.FillTop.ToVector4(), style.FillBottom.ToVector4(), style.Outline.ToVector4(),
        style.Light.ToVector4(), style.Dark.ToVector4());

    /// <summary>
    /// Which band of a <paramref name="size"/> box drawn in <paramref name="style"/> the point <paramref name="p"/> is
    /// in. Each edge's distance is counted in whole pixels; a corner's is the sum of its two edges' (an L1 staircase),
    /// so the cut and the rings around it step one pixel per row. The inner bands go to the light side when the point
    /// is no farther from the top or left edge than from the bottom or right one.
    /// </summary>
    public static BevelBand Classify(Vector2 p, Vector2 size, in BevelStyle style)
    {
        var left = MathF.Floor(p.X / PixelSize);
        var right = MathF.Floor((size.X - p.X) / PixelSize);
        var top = MathF.Floor(p.Y / PixelSize);
        var bottom = MathF.Floor((size.Y - p.Y) / PixelSize);
        var nearX = MathF.Min(left, right);
        var nearY = MathF.Min(top, bottom);
        var edge = MathF.Min(nearX, nearY);
        var corner = nearX + nearY;

        if (corner < style.Chamfer)
            return BevelBand.Outside;
        if (edge < style.OutlinePixels || corner < style.Chamfer + style.OutlinePixels)
            return BevelBand.Outline;
        var rim = style.OutlinePixels + style.BevelPixels;
        if (edge < rim || corner < style.Chamfer + rim)
            return MathF.Min(top, left) <= MathF.Min(bottom, right) ? BevelBand.Light : BevelBand.Dark;
        return BevelBand.Fill;
    }

    /// <summary>The color <paramref name="style"/> draws at <paramref name="p"/>: its band's color, the fill graded
    /// from top to bottom, transparent outside the corners.</summary>
    public static Rgba Shade(Vector2 p, Vector2 size, in BevelStyle style) =>
        Classify(p, size, style) switch
        {
            BevelBand.Outside => Rgba.Transparent,
            BevelBand.Outline => style.Outline,
            BevelBand.Light => style.Light,
            BevelBand.Dark => style.Dark,
            _ => Rgba.Lerp(style.FillTop, style.FillBottom, size.Y > 0f ? p.Y / size.Y : 0f),
        };
}
