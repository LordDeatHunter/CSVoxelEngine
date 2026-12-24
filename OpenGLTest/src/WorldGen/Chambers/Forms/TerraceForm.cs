using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// Stepped shelves across a chamber's floor at <paramref name="floorY"/>: the floor rises toward one wall along the
/// heading (<paramref name="cos"/>, <paramref name="sin"/>) in <paramref name="steps"/> shelves of
/// <paramref name="stepHeight"/>, starting <paramref name="start"/> of the <paramref name="span"/> from the middle; each
/// shelf's edge wanders so the steps read as eroded beds, not stairs. Solid all the way down, so it is rooted.
/// </summary>
internal sealed class TerraceForm(ChamberBox bounds, float x, float z, float floorY, float cos, float sin, float span,
    float start, float stepHeight, int steps, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var u = dx * cos + dz * sin;
        var v = dz * cos - dx * sin;
        var phase = SplitMix64.Unit(hash, 0) * MathF.Tau;
        var wander = 1.6f * MathF.Sin(v * 0.29f + phase) + 0.9f * MathF.Sin(v * 0.71f - phase * 1.3f);
        var level = MathF.Floor(Math.Clamp(((u + wander) / span - start) * steps, 0f, steps));
        return y1 + 0.5f < floorY + level * stepHeight;
    }
}
