using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A hill on a chamber's floor at <paramref name="floorY"/>: a bell <paramref name="radius"/> across and
/// <paramref name="height"/> high, carrying a second, smaller bell (<paramref name="topRadius"/>,
/// <paramref name="topHeight"/>) offset to (<paramref name="topX"/>, <paramref name="topZ"/>) on its slope: the hill on a
/// hill. With no second bell it is a mound or a scree heap. Its surface steps in beds. Solid all the way down, so it is
/// rooted in the floor.
/// </summary>
internal sealed class HillForm(ChamberBox bounds, float x, float z, float floorY, float radius, float height,
    float topX, float topZ, float topRadius, float topHeight, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var px = x1 + 0.5f;
        var pz = z1 + 0.5f;
        var surface = floorY + height * Bell(px - x, pz - z, radius) + topHeight * Bell(px - topX, pz - topZ, topRadius);
        // Beds: the slope steps a block at a time where the jitter says so, rather than a smooth dome
        return y1 + 0.5f < surface + 0.6f * Layer(hash, (int)MathF.Floor(surface), 2);
    }

    // (1 - t^2)^2 inside the radius, 0 past it: a smooth bell with a flat-footed edge
    private static float Bell(float dx, float dz, float r)
    {
        if (r <= 0f) return 0f;
        var t2 = (dx * dx + dz * dz) / (r * r);
        if (t2 >= 1f) return 0f;
        var k = 1f - t2;
        return k * k;
    }
}
