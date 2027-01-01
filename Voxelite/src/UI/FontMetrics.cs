using System;
using System.IO;
using System.Numerics;
using StbTrueTypeSharp;
using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// A TrueType font's printable ASCII range baked with <c>stbtt_BakeFontBitmap</c>, and everything that is pure CPU
/// work on it: each glyph's atlas UV rect, measuring a run, laying it out and sizing it by cap height. GL-free, so a
/// headless test can measure the real fonts; <see cref="BitmapFont"/> adds the GL atlas texture.
/// </summary>
public class FontMetrics
{
    public const int FirstChar = 32;
    public const int NumChars = 96;

    private const float BakePixelHeight = 32f;
    private const int MinAtlasSide = 512;
    private const int MaxAtlasSide = 2048;

    private readonly StbTrueType.stbtt_bakedchar[] _baked = new StbTrueType.stbtt_bakedchar[NumChars];
    // Null for glyphs with no ink (space and friends); Layout skips them.
    private readonly UvRect?[] _glyphUv = new UvRect?[NumChars];
    // Multiplies every draw scale, so one scale means the same digit cap height in every font (MatchCapHeight).
    private float _unit = 1f;
    private byte[]? _coverage;

    /// <summary>The square atlas' side in texels.</summary>
    protected int AtlasSide { get; }

    /// <summary>Bakes the font at <paramref name="path"/>, growing the atlas until every core glyph fits.</summary>
    public FontMetrics(string path)
    {
        var ttf = File.ReadAllBytes(path);
        var side = MinAtlasSide;
        while (true)
        {
            var bitmap = new byte[side * side];
            Array.Clear(_baked, 0, _baked.Length);
            if (TryBake(ttf, side, bitmap))
            {
                AtlasSide = side;
                _coverage = bitmap;
                ComputeGlyphUvs(side);
                return;
            }

            side *= 2;
            if (side > MaxAtlasSide)
                throw new InvalidOperationException(
                    $"Font '{path}' does not fit in a {MaxAtlasSide}x{MaxAtlasSide} atlas at {BakePixelHeight}px.");
        }
    }

    /// <summary>The baked coverage bytes (top row first), handed over once for the GL upload and then dropped.</summary>
    protected byte[] TakeCoverage()
    {
        var coverage = _coverage ?? throw new InvalidOperationException("The font's coverage was already taken.");
        _coverage = null;
        return coverage;
    }

    /// <summary>
    /// Draw scale mapping the digit cap-height to <paramref name="pixels"/> on screen, so
    /// callers size text by its actual digit height instead of the font's em size.
    /// </summary>
    public float ScaleForCapHeight(float pixels) => pixels / (DigitHeight * _unit);

    /// <summary>
    /// Rescales this font so a draw scale gives the same digit cap height as it does in <paramref name="reference"/>:
    /// a second font then takes the scales already computed for the first, and only the glyph shapes and widths
    /// change.
    /// </summary>
    public void MatchCapHeight(FontMetrics reference) => _unit = reference.DigitHeight * reference._unit / DigitHeight;

    // The baked digit's height in atlas pixels: the cap height every size is measured by
    private float DigitHeight
    {
        get
        {
            var digit = _baked['0' - FirstChar];
            return Math.Max(1, digit.y1 - digit.y0);
        }
    }

    /// <summary>Pixel size of <paramref name="text"/> at <paramref name="scale"/>, for anchoring.</summary>
    public Vector2 MeasureSize(ReadOnlySpan<char> text, float scale)
    {
        var n = Scan(text, scale, default, out var width, out var minY, out var maxY);
        return n == 0 ? Vector2.Zero : new Vector2(width, maxY - minY);
    }

    /// <summary>
    /// Lays <paramref name="text"/> out with its top-left corner at <paramref name="topLeft"/>
    /// (screen pixels, Y down). Writes up to <paramref name="outInstances"/>'s length and
    /// returns how many were written (size it to the text length to draw the text whole).
    /// Unknown and empty glyphs (like space) advance the pen but emit nothing.
    /// </summary>
    public int Layout(ReadOnlySpan<char> text, Vector2 topLeft, float scale, Span<GlyphInstance> outInstances)
    {
        // The ink top anchors the run, so a first pass finds it and the second writes the instances.
        Scan(text, scale, default, out _, out var minY, out _);
        return Scan(text, scale, outInstances, out _, out _, out _, topLeft, minY);
    }

    /// <summary>
    /// Lays <paramref name="text"/> out starting at <paramref name="left"/> with the digit cap box
    /// centered on <paramref name="centerY"/>. Unlike <see cref="Layout"/> the vertical place does not
    /// depend on which glyphs the string holds (no ascender or descender shifts it), so one-line
    /// labels in a box all center by the same rule.
    /// </summary>
    public int LayoutCentered(ReadOnlySpan<char> text, float left, float centerY, float scale,
        Span<GlyphInstance> outInstances)
    {
        var digit = _baked['0' - FirstChar];
        var capCenter = (digit.yoff + (digit.y1 - digit.y0) * 0.5f) * scale * _unit;
        return Scan(text, scale, outInstances, out _, out _, out _, new Vector2(left, centerY), capCenter);
    }

    // Bakes the printable ASCII range into bitmap (top-first coverage bytes). The bake
    // wrapper reports success on partial overflows (a negative row count still compares
    // nonzero), so every core glyph must be confirmed present — anything missing means the
    // atlas is too small and the caller retries larger. Space is legitimately empty.
    private bool TryBake(byte[] ttf, int side, byte[] bitmap)
    {
        if (!StbTrueType.stbtt_BakeFontBitmap(ttf, 0, BakePixelHeight, bitmap, side, side,
                FirstChar, NumChars, _baked))
            return false;

        foreach (var c in "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz")
        {
            var b = _baked[c - FirstChar];
            if (b.x1 <= b.x0 || b.y1 <= b.y0)
                return false;
        }

        return true;
    }

    // One atlas UV rect per non-empty glyph, in the same convention the chunk mesher uses
    // (Min is the top-left of the tile), so the existing UI transform draws them upright.
    private void ComputeGlyphUvs(int side)
    {
        for (var i = 0; i < NumChars; i++)
        {
            var b = _baked[i];
            if (b.x1 <= b.x0 || b.y1 <= b.y0)
                continue;

            _glyphUv[i] = new UvRect(
                new Vector2(b.x0 / (float)side, b.y0 / (float)side),
                new Vector2(b.x1 / (float)side, b.y1 / (float)side));
        }
    }

    // Walks the text with the pen starting at the origin and Y growing down from the baseline
    // (stbtt_GetBakedQuad mutates only the pen's X; there are no line breaks here), counting every
    // inked glyph and tracking the ink's vertical extent. With a non-empty `instances` it also
    // writes each glyph (at most that many) placed from topLeft, shifted up by anchorY; the return
    // value is the number of glyphs counted or written.
    private unsafe int Scan(ReadOnlySpan<char> text, float scale, Span<GlyphInstance> instances,
        out float width, out float minY, out float maxY, Vector2 topLeft = default, float anchorY = 0f)
    {
        minY = 0f;
        maxY = 0f;
        scale *= _unit;

        var n = 0;
        var x = 0f;
        var write = !instances.IsEmpty;

        fixed (StbTrueType.stbtt_bakedchar* baked = _baked)
        {
            for (var i = 0; i < text.Length; i++)
            {
                var index = text[i] - FirstChar;
                if (index < 0 || index >= NumChars)
                    continue;

                StbTrueType.stbtt_aligned_quad q;
                var qx = x;
                var qy = 0f;
                StbTrueType.stbtt_GetBakedQuad(baked, AtlasSide, AtlasSide, index, &qx, &qy, &q, 1);
                x = qx;

                if (_glyphUv[index] == null)
                    continue;

                var x0 = q.x0 * scale;
                var x1 = q.x1 * scale;
                var y0 = q.y0 * scale;
                var y1 = q.y1 * scale;
                if (n == 0)
                {
                    minY = y0;
                    maxY = y1;
                }
                else
                {
                    minY = Math.Min(minY, y0);
                    maxY = Math.Max(maxY, y1);
                }

                if (write)
                {
                    if (n >= instances.Length)
                        break;
                    instances[n] = new GlyphInstance(
                        new Vector2(topLeft.X + (x0 + x1) * 0.5f, topLeft.Y + (y0 + y1) * 0.5f - anchorY),
                        new Vector2(x1 - x0, y1 - y0), _glyphUv[index]!.Value);
                }

                n++;
            }
        }

        width = x * scale;
        return n;
    }
}
