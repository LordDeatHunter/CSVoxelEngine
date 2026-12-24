using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A rock spire: a cone <paramref name="radius"/> at its base on <paramref name="baseY"/>, tapering to a point
/// <paramref name="height"/> away, leaning by (<paramref name="leanX"/>, <paramref name="leanZ"/>) per block; standing
/// on the floor, or hanging from the roof as a great tooth when <paramref name="hanging"/>. Its base runs on into the
/// floor (or the roof), so it is rooted.
/// </summary>
internal sealed class SpireForm(ChamberBox bounds, float x, float z, float baseY, float radius, float height,
    bool hanging, float leanX, float leanZ, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        var h = hanging ? baseY - cy : cy - baseY;
        if (h >= height) return false;
        var dx = x1 + 0.5f - x - leanX * h;
        var dz = z1 + 0.5f - z - leanZ * h;
        var t = MathF.Max(h, 0f) / height;
        // Concave flanks: a wide foot and a sharp tip, its beds stepping the outline
        var r = radius * MathF.Pow(1f - t, 1.5f) * (1f + 0.6f * MathF.Exp(-MathF.Max(h, 0f) / 1.5f))
                * (1f + 0.08f * Layer(hash, y1, 2));
        return dx * dx + dz * dz < r * r;
    }
}
