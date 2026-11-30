using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// The GL-free twin of <c>ui-fragment.glsl</c>'s pixel bevel (<c>uBevel</c> 1), the look of every panel, button, chip,
/// field and scrollbar: the box is cut into art pixels of <see cref="PixelSize"/> canvas units counted in from each
/// edge, so the outline, the light top-left band, the dark bottom-right band and the staircase corners stay crisp and
/// symmetric at any box size. A worn style chips its rim down to bare metal at the corners, where hands catch it, in
/// a pattern its seed picks; a riveted one sets a rivet in each corner.
/// <c>p</c> is a point in the box in canvas units with y down. <see cref="For"/> packs exactly what
/// <c>BevelRenderer</c> uploads. Change the shader and this class together (shader-sync skill).
/// </summary>
public static class Bevel
{
    /// <summary>Canvas units per art pixel: kongtext's own pixel at the body text size.</summary>
    public const float PixelSize = 2f;

    /// <summary>How many pixels along an edge, past the corner's cut, the wear thins out to nothing over.</summary>
    public const float WearReach = 4f;

    /// <summary>The bevel's uniforms, one field per <c>uBevel*</c> vec4 of ui-fragment.glsl.</summary>
    /// <param name="Box">uBevelBox: (size x, size y, pixel size, chamfer pixels).</param>
    /// <param name="Shape">uBevelShape: (outline pixels, bevel pixels, 0, 0).</param>
    /// <param name="FillTop">uBevelFillTop, 0..1 straight alpha (as are the rest).</param>
    /// <param name="FillBottom">uBevelFillBottom.</param>
    /// <param name="Outline">uBevelOutline.</param>
    /// <param name="Light">uBevelLight.</param>
    /// <param name="Dark">uBevelDark.</param>
    /// <param name="Wear">uBevelWear: (wear 0..1, seed, rivet inset pixels (0 = none), 0).</param>
    /// <param name="Bare">uBevelBare: the bare metal under the paint (chips and the rivets' lit pixel).</param>
    public readonly record struct Inputs(Vector4 Box, Vector4 Shape, Vector4 FillTop, Vector4 FillBottom,
        Vector4 Outline, Vector4 Light, Vector4 Dark, Vector4 Wear, Vector4 Bare);

    /// <summary>The uniforms that draw <paramref name="style"/> over a box of <paramref name="size"/> canvas units, its
    /// wear laid out by <paramref name="seed"/>.</summary>
    public static Inputs For(in BevelStyle style, Vector2 size, int seed = 0) => new(
        new Vector4(size.X, size.Y, PixelSize, style.Chamfer),
        new Vector4(style.OutlinePixels, style.BevelPixels, 0f, 0f),
        style.FillTop.ToVector4(), style.FillBottom.ToVector4(), style.Outline.ToVector4(),
        style.Light.ToVector4(), style.Dark.ToVector4(),
        new Vector4(style.Wear, SeedRange(seed), style.Rivet, 0f), style.Bare.ToVector4());

    /// <summary>A stable seed for a labeled widget (FNV-1a over the label), so a button keeps its chips across runs,
    /// while it scrolls and while it is held down.</summary>
    public static int SeedOf(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
            hash = (hash ^ c) * 16777619u;
        return SeedRange((int)hash);
    }

    /// <summary>A stable seed for an unlabeled box, from its size.</summary>
    public static int SeedOf(Vector2 size) => SeedRange((int)size.X * 7919 + (int)size.Y);

    // Seeds travel as a float uniform, so they stay below 2^16 to be exact
    private static int SeedRange(int seed) => seed & 0xFFFF;

    /// <summary>The 0..1 chip roll of art pixel (<paramref name="x"/>, <paramref name="y"/>) under
    /// <paramref name="seed"/>, an integer hash the shader's <c>BevelHash</c> repeats bit for bit.</summary>
    public static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)seed * 0xCB1AB31Fu;
            h ^= h >> 13;
            h *= 0x5BD1E995u;
            h ^= h >> 15;
            return (h & 0xFFFFFFu) / 16777216f;
        }
    }

    /// <summary>
    /// Which band of a <paramref name="size"/> box drawn in <paramref name="style"/> the point <paramref name="p"/> is
    /// in. Each edge's distance is counted in whole pixels; a corner's is the sum of its two edges' (an L1 staircase),
    /// so the cut and the rings around it step one pixel per row. A rivet is a 2x2 dot <see cref="BevelStyle.Rivet"/>
    /// pixels in from each corner, its top-left pixel lit. The rim and the fill's first ring chip to bare metal where
    /// the <paramref name="seed"/>'s roll falls under the wear, which is full at the cut and gone
    /// <see cref="WearReach"/> pixels past it. The inner bands go to the light side when the point is no farther from
    /// the top or left edge than from the bottom or right one.
    /// </summary>
    public static BevelBand Classify(Vector2 p, Vector2 size, in BevelStyle style, int seed = 0)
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
        if (style.Rivet > 0 && nearX >= style.Rivet && nearX <= style.Rivet + 1 && nearY >= style.Rivet &&
            nearY <= style.Rivet + 1)
        {
            var litX = left <= right ? left == style.Rivet : right == style.Rivet + 1;
            var litY = top <= bottom ? top == style.Rivet : bottom == style.Rivet + 1;
            return litX && litY ? BevelBand.RivetLight : BevelBand.Rivet;
        }
        var rim = style.OutlinePixels + style.BevelPixels;
        if (style.Wear > 0f && (edge < rim + 1 || corner < style.Chamfer + rim + 1))
        {
            var along = corner - style.Chamfer - style.OutlinePixels;
            var chance = style.Wear * (1f - along / WearReach);
            if (Hash((int)left, (int)top, SeedRange(seed)) < chance)
                return BevelBand.Wear;
        }
        if (edge < rim || corner < style.Chamfer + rim)
            return MathF.Min(top, left) <= MathF.Min(bottom, right) ? BevelBand.Light : BevelBand.Dark;
        return BevelBand.Fill;
    }

    /// <summary>The color <paramref name="style"/> draws at <paramref name="p"/>: its band's color, the fill graded
    /// from top to bottom, transparent outside the corners.</summary>
    public static Rgba Shade(Vector2 p, Vector2 size, in BevelStyle style, int seed = 0) =>
        Classify(p, size, style, seed) switch
        {
            BevelBand.Outside => Rgba.Transparent,
            BevelBand.Outline or BevelBand.Rivet => style.Outline,
            BevelBand.Light => style.Light,
            BevelBand.Dark => style.Dark,
            BevelBand.Wear or BevelBand.RivetLight => style.Bare,
            _ => Rgba.Lerp(style.FillTop, style.FillBottom, size.Y > 0f ? p.Y / size.Y : 0f),
        };
}
