using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A table rock: a broad cap <paramref name="capRadius"/> across and <paramref name="capThickness"/> deep, its top at
/// <paramref name="topY"/> rounded at the rim, on a neck <paramref name="neckRadius"/> thick that flares into the floor
/// at <paramref name="floorY"/> and widens under the cap. Its outline is lobed and bedded. The neck runs on down into the
/// floor, so it is rooted.
/// </summary>
internal sealed class TableRockForm(ChamberBox bounds, float x, float z, float floorY, float topY, float neckRadius,
    float capRadius, float capThickness, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        if (cy > topY) return false;
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var d = MathF.Sqrt(dx * dx + dz * dz);
        var angle = MathF.Atan2(dz, dx);
        var lobes = 1f + 0.16f * MathF.Sin(3f * angle + SplitMix64.Unit(hash, 0) * MathF.Tau)
                       + 0.08f * MathF.Sin(5f * angle + SplitMix64.Unit(hash, 1) * MathF.Tau);
        var capBottom = topY - capThickness;
        float radius;
        if (cy >= capBottom)
        {
            var c = (cy - capBottom) / capThickness;
            radius = capRadius * (1f - 0.35f * c * c);
        }
        else
        {
            // The neck: flared at the floor, swelling into the cap's underside
            var foot = MathF.Exp(-MathF.Max(cy - floorY, 0f) / 2.5f);
            var under = MathUtils.SmoothStep(capBottom - 4f, capBottom, cy);
            radius = MathF.Max(neckRadius * (1f + 1.2f * foot), MathUtils.Lerp(neckRadius, capRadius * 0.8f, under * under));
        }
        return d < radius * lobes * (1f + 0.06f * Layer(hash, y1, 2));
    }
}
