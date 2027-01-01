using System;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// A thing's picture as the book draws it, GL-free: a <see cref="Size"/> square of ink made from the thing's own icon
/// (its outline and darker parts in full ink, its middle tones faded, its lightest left as bare paper) and the order
/// the pen lays it down in, the outline first and round the shape, then the shading across it. <see cref="Reveal"/>
/// gives the picture at any share of its ink: more ink never takes a texel back, and all of it shows every texel.
/// </summary>
public sealed class InkSketch
{
    public const int Size = 32;

    /// <summary>The share of the ink the outline takes.</summary>
    private const float OutlineShare = 0.45f;

    // Ink is a dark glaze over the page under it, so it is darker than its paper in any light
    private static readonly (byte R, byte G, byte B, byte A) Ink = (44, 22, 18, 225);
    private static readonly (byte R, byte G, byte B, byte A) Faded = (44, 22, 18, 120);

    // Per texel: 0 bare paper, 1 full ink, 2 faded ink; and the share of ink at which it appears
    private readonly byte[] _tone = new byte[Size * Size];
    private readonly float[] _order = new float[Size * Size];

    /// <summary>How many texels the whole picture inks.</summary>
    public int Texels { get; }

    private InkSketch(int texels) => Texels = texels;

    /// <summary>The sketch of an icon: <paramref name="rgba"/> is <see cref="Size"/> square, top row first; a texel
    /// counts as part of the thing from <paramref name="alphaCut"/> up.</summary>
    public static InkSketch From(ReadOnlySpan<byte> rgba, byte alphaCut = 96)
    {
        if (rgba.Length != Size * Size * 4) throw new ArgumentException("An icon is 32 by 32 RGBA.", nameof(rgba));
        Span<bool> solid = stackalloc bool[Size * Size];
        Span<float> light = stackalloc float[Size * Size];
        var count = 0;
        for (var i = 0; i < Size * Size; i++)
        {
            solid[i] = rgba[i * 4 + 3] >= alphaCut;
            if (!solid[i]) continue;
            light[i] = 0.3f * rgba[i * 4] + 0.59f * rgba[i * 4 + 1] + 0.11f * rgba[i * 4 + 2];
            count++;
        }
        var (dark, mid) = Thresholds(solid, light, count);

        var tones = new byte[Size * Size];
        var orders = new float[Size * Size];
        var inked = 0;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var i = y * Size + x;
            if (!solid[i]) continue;
            var edge = x == 0 || y == 0 || x == Size - 1 || y == Size - 1
                       || !solid[i - 1] || !solid[i + 1] || !solid[i - Size] || !solid[i + Size];
            if (edge)
            {
                // The pen goes once round the shape
                var turn = (MathF.Atan2(y - Size * 0.5f, x - Size * 0.5f) + MathF.PI) / MathF.Tau;
                tones[i] = 1;
                orders[i] = turn * OutlineShare;
            }
            else if (light[i] <= mid)
            {
                // The shading follows in strokes from the top left, a little ragged
                var sweep = (x + y) / (2f * (Size - 1));
                tones[i] = (byte)(light[i] <= dark ? 1 : 2);
                orders[i] = OutlineShare + (1f - OutlineShare) * MathUtils.Clamp01(sweep * 0.85f + Jitter(x, y) * 0.15f);
            }
            else continue;
            inked++;
        }
        var sketch = new InkSketch(inked);
        tones.CopyTo(sketch._tone, 0);
        orders.CopyTo(sketch._order, 0);
        return sketch;
    }

    /// <summary>Writes the picture at <paramref name="ink"/> (0..1) of its ink into <paramref name="rgba"/>
    /// (<see cref="Size"/> square, top row first) and returns how many texels are inked.</summary>
    public int Reveal(float ink, Span<byte> rgba)
    {
        rgba.Clear();
        var shown = 0;
        for (var i = 0; i < _tone.Length; i++)
        {
            if (_tone[i] == 0 || _order[i] > ink) continue;
            var (r, g, b, a) = _tone[i] == 1 ? Ink : Faded;
            rgba[i * 4] = r;
            rgba[i * 4 + 1] = g;
            rgba[i * 4 + 2] = b;
            rgba[i * 4 + 3] = a;
            shown++;
        }
        return shown;
    }

    // The lightness under which a texel is dark (full ink) and under which it is a middle tone (faded ink): the
    // shape's own darkest third and its next third, so a pale thing and a dark one both get shading
    private static (float Dark, float Mid) Thresholds(ReadOnlySpan<bool> solid, ReadOnlySpan<float> light, int count)
    {
        if (count == 0) return (0f, 0f);
        Span<int> histogram = stackalloc int[256];
        for (var i = 0; i < solid.Length; i++)
            if (solid[i]) histogram[(int)light[i]]++;
        float dark = 0f, mid = 0f;
        var seen = 0;
        for (var level = 0; level < 256; level++)
        {
            seen += histogram[level];
            if (seen * 3 < count) dark = level;
            if (seen * 3 < count * 2) mid = level;
        }
        return (dark, mid);
    }

    private static float Jitter(int x, int y)
    {
        var h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }
}
