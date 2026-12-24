using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A ledge round a chamber's wall: a shelf at <paramref name="ledgeY"/> growing <paramref name="width"/> out of the wall
/// into the room, <paramref name="thickness"/> deep at its outer edge and thicker toward the wall (a wedge), its edge
/// wandering in and out. It grows from the wall itself (the cell's distance to the domes), so it is rooted in it.
/// </summary>
internal sealed class LedgeForm(ChamberBox bounds, float x, float z, float ledgeY, float width, float thickness, ulong hash)
    : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var angle = MathF.Atan2(z1 + 0.5f - z, x1 + 0.5f - x);
        var phase = SplitMix64.Unit(hash, 0) * MathF.Tau;
        var reach = width * (0.65f + 0.35f * MathF.Sin(3f * angle + phase) * MathF.Sin(5f * angle - phase));
        if (siteDistance < -reach) return false;
        // Thicker toward the wall: the shelf hangs under itself as a wedge, its top a level walk
        var depth = thickness * (1f + 1.5f * (siteDistance + reach) / MathF.Max(reach, 0.5f));
        var cy = y1 + 0.5f;
        return cy <= ledgeY && cy > ledgeY - depth;
    }
}
