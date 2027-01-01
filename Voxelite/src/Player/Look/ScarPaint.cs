using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>The scars of one look as a single paint, and how they cross the features of the face: over the brow, the lids and the
/// lips, never over an open eye, and on over the nose, which stands before the skin they are painted on. GL-free.</summary>
internal sealed class ScarPaint
{
    // Darker than this in every channel a texel is a lash
    private const byte LashLevel = 64;

    // How far beside a triangle (barycentric) a texel's middle may lie and still show on it
    private const float Rim = 0.15f;

    private readonly byte[] _pixels;
    private readonly byte[] _tinted;

    private ScarPaint(byte[] pixels, Rgba skin)
    {
        _pixels = pixels;
        _tinted = LookTint.Apply(pixels, skin);
    }

    /// <summary>The scars of <paramref name="look"/>, null for none.</summary>
    internal static ScarPaint? Of(PlayerLook look)
    {
        byte[]? all = null;
        foreach (var id in look.ScarIds)
        {
            if (Scars.Find(id) is not { } scar) continue;
            all ??= new byte[scar.Paint.Pixels.Length];
            for (var i = 0; i < all.Length; i += 4)
                if (scar.Paint.Pixels[i + 3] != 0) scar.Paint.Pixels.AsSpan(i, 4).CopyTo(all.AsSpan(i));
        }
        return all == null ? null : new ScarPaint(all, LookStyles.ColorOf(look, LookColor.Skin));
    }

    /// <summary>Lays the scars on the bare skin.</summary>
    internal void LayOn(Span<byte> skin)
    {
        for (var i = 0; i < _pixels.Length; i += 4)
            if (_pixels[i + 3] != 0) _tinted.AsSpan(i, 4).CopyTo(skin[i..]);
    }

    /// <summary>Lays the scars over what a feature of the face in <paramref name="slot"/> has just covered of the texels
    /// <paramref name="texels"/> (bytes) of the skin.</summary>
    internal void LayOver(LookSlot slot, ReadOnlySpan<byte> feature, Range texels, Span<byte> skin)
    {
        if (slot is not (LookSlot.Eyes or LookSlot.Nose or LookSlot.Mouth)) return;
        var (start, length) = texels.GetOffsetAndLength(_pixels.Length);
        for (var i = start; i < start + length; i += 4)
            if (_pixels[i + 3] != 0 && feature[i + 3] != 0 && IsSkin(slot, feature[i], feature[i + 1], feature[i + 2]))
                _tinted.AsSpan(i, 4).CopyTo(skin[i..]);
    }

    // Brows, lids and shadows are gray and the lashes on a lid dark; the lips are an accent as the iris is, but skin. What is left
    // is the eyeball, a tear before the skin, or the inside of the mouth
    private static bool IsSkin(LookSlot slot, byte r, byte g, byte b) =>
        r == g && g == b || (r == 0 && g == 0 ? slot == LookSlot.Mouth : Math.Max(r, Math.Max(g, b)) < LashLevel);

    /// <summary>The skin of a model that stands before the face (<paramref name="tinted"/>, in the character's colors) with what of the
    /// scars lies behind each of its texels, in shades of the texel's own color.</summary>
    internal byte[] CarryOnto(PlayerRig feature, byte[] tinted)
    {
        var carried = (byte[])tinted.Clone();
        foreach (var (texel, point) in TexelsOf(feature))
        {
            if (BodySheet.OnFace(point) is not var (column, row)) continue;
            var scar = (row * BodySheet.Width + column) * 4;
            if (_pixels[scar + 3] == 0) continue;
            var i = texel * 4;
            var shade = LookTint.Shade(new Rgba(tinted[i], tinted[i + 1], tinted[i + 2]), _pixels[scar]);
            (carried[i], carried[i + 1], carried[i + 2]) = (shade.R, shade.G, shade.B);
        }
        return carried;
    }

    /// <summary>Every texel of a model's texture that shows on it, with the point of the model (blocks, model space) it shows
    /// on.</summary>
    internal static IEnumerable<(int Texel, Vector3 Point)> TexelsOf(PlayerRig model)
    {
        var size = new Vector2(model.TextureWidth, model.TextureHeight);
        foreach (var part in model.Parts.Values)
            foreach (var cube in part.Cubes)
                foreach (var face in cube.Outline())
                    for (var i = 2; i < face.Positions.Length; i++)
                        foreach (var (column, row, weights) in Covered(face.Uvs[0] * size, face.Uvs[i - 1] * size, face.Uvs[i] * size, size))
                            yield return (row * model.TextureWidth + column, part.Pivot + face.Positions[0] * weights.X
                                + face.Positions[i - 1] * weights.Y + face.Positions[i] * weights.Z);
    }

    // The texels whose middle a triangle of the texture covers, with the weights of its corners there
    private static IEnumerable<(int Column, int Row, Vector3 Weights)> Covered(Vector2 a, Vector2 b, Vector2 c, Vector2 size)
    {
        var area = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
        if (MathF.Abs(area) < 1e-6f) yield break;
        var low = Vector2.Max(Vector2.Min(a, Vector2.Min(b, c)), Vector2.Zero);
        var high = Vector2.Min(Vector2.Max(a, Vector2.Max(b, c)), size - Vector2.One);
        for (var row = (int)low.Y; row <= (int)high.Y; row++)
            for (var column = (int)low.X; column <= (int)high.X; column++)
            {
                var at = new Vector2(column + 0.5f, row + 0.5f) - c;
                var first = ((b.Y - c.Y) * at.X + (c.X - b.X) * at.Y) / area;
                var second = ((c.Y - a.Y) * at.X + (a.X - c.X) * at.Y) / area;
                var weights = new Vector3(first, second, 1f - first - second);
                if (MathF.Min(weights.X, MathF.Min(weights.Y, weights.Z)) >= -Rim) yield return (column, row, weights);
            }
    }
}
