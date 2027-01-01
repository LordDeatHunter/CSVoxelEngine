using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A floating-looking slab held up by one thin leg: a <see cref="TiltedSlab"/> resting on a column
/// <paramref name="legRadius"/> thick that rises from the floor at <paramref name="floorY"/> (flaring into it) to the
/// slab's center. The leg runs on down into the floor, so slab and leg are rooted.
/// </summary>
internal sealed class HeldSlabForm(ChamberBox bounds, TiltedSlab slab, float floorY, float legRadius) : ChamberForm(bounds)
{
    public override bool Contains(int x, int y, int z, float siteDistance)
    {
        if (slab.Contains(x, y, z)) return true;
        var cy = y + 0.5f;
        if (cy > slab.CenterY) return false;
        var dx = x + 0.5f - slab.CenterX;
        var dz = z + 0.5f - slab.CenterZ;
        var r = legRadius * (1f + 1.1f * MathF.Exp(-MathF.Max(cy - floorY, 0f) / 2f));
        return dx * dx + dz * dz < r * r;
    }
}
