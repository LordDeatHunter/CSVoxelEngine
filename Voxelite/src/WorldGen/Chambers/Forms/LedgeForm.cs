using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A shelf on a chamber's wall: a level walk at <paramref name="ledgeY"/> growing out of the wall into the room over the
/// headings <paramref name="fromAngle"/> to <paramref name="fromAngle"/> + <paramref name="sweep"/> round
/// (<paramref name="x"/>, <paramref name="z"/>), up to <paramref name="width"/> wide in its middle and narrowing to
/// nothing at its ends, so it grows out of the wall and back into it. It is <paramref name="thickness"/> deep at its
/// outer edge and thicker toward the wall (a wedge), its edge wandering with the noise. It grows from the wall itself
/// (the cell's distance to the domes), so it is rooted in it.
/// </summary>
internal sealed class LedgeForm(ChamberBox bounds, float x, float z, float ledgeY, float fromAngle, float sweep, float width,
    float thickness, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        if (cy > ledgeY || cy < ledgeY - thickness * 3.5f) return false;
        var angle = MathF.Atan2(z1 + 0.5f - z, x1 + 0.5f - x) - fromAngle;
        angle -= MathF.Floor(angle / MathF.Tau) * MathF.Tau;
        if (angle > sweep) return false;
        var along = angle / sweep;
        var taper = MathF.Sin(MathF.PI * along);
        var reach = width * MathF.Sqrt(taper) * (0.8f + 0.3f * Rough(x1, 0, z1, 3f, hash));
        if (reach < 0.8f || siteDistance < -reach) return false;
        // Thicker toward the wall: the shelf hangs under itself as a wedge, its top a level walk
        var depth = thickness * (1f + 1.5f * (siteDistance + reach) / MathF.Max(reach, 0.5f));
        return cy > ledgeY - depth;
    }

    /// <summary>
    /// Grows two to four shelves on the wall at different heights, each sweeping a share of the way round, the higher
    /// ones narrower: balconies a passage's upper bore may open onto.
    /// </summary>
    public static void PlaceShelves(FormRoom room)
    {
        var rng = room.Rng;
        if (room.Main.Height < 8f) return;
        var count = Math.Clamp((int)(room.Main.Height / 6f), 2, 4);
        var angle = rng.NextFloat() * MathF.Tau;
        for (var i = 0; i < count; i++)
        {
            var y = MathF.Floor(room.Main.FloorY + room.Main.Height * rng.NextFloat(0.22f, 0.6f));
            var sweep = rng.NextFloat(0.7f, 2.2f);
            var width = rng.NextFloat(2.5f, 5f) * (1.2f - (y - room.Main.FloorY) / room.Main.Height);
            var thickness = rng.NextFloat(1f, 1.8f);
            var box = new ChamberBox(room.Box.MinX, (int)MathF.Floor(y - thickness * 3.5f) - 1, room.Box.MinZ,
                room.Box.MaxX, (int)y + 1, room.Box.MaxZ);
            room.Add(new LedgeForm(box, room.Main.X, room.Main.Z, y, angle, sweep, width, thickness, rng.NextULong()));
            angle += sweep + rng.NextFloat(0.4f, 1.6f);
        }
    }
}
