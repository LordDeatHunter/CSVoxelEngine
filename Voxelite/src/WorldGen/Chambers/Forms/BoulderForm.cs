using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// One block of breakdown: a slab fallen from the roof (<see cref="TiltedSlab"/>, tilted and jagged) lying sunk into the
/// floor or into the block under it, so it is rooted.
/// </summary>
internal sealed class BoulderForm(ChamberBox bounds, TiltedSlab slab) : ChamberForm(bounds)
{
    public override bool Contains(int x, int y, int z, float siteDistance) => slab.Contains(x, y, z);

    /// <summary>
    /// Places breakdown round the focus: heaps of fallen slabs, a first tier sunk into the floor and a second leaning
    /// on it, the blocks of one heap of a size, as if one stretch of the roof came down.
    /// </summary>
    public static void PlaceHeaps(FormRoom room)
    {
        var rng = room.Rng;
        var heaps = Math.Clamp((int)(room.Area / 1000f) + 1, 1, 4);
        for (var h = 0; h < heaps; h++)
        {
            var size = MathF.Min(rng.NextFloat(2.5f, 6f), room.Main.Height * 0.25f);
            var reach = size * 2.6f;
            if (!room.TryFloorSpot(reach, out var cx, out var cz)) continue;
            room.TakeFloor(cx, cz, reach);
            var span = room.SpanAt(cx, cz);
            var first = rng.NextInt(2, 5);
            for (var i = 0; i < first; i++)
            {
                var a = rng.NextFloat() * MathF.Tau;
                var r = i == 0 ? 0f : rng.NextFloat(0.6f, 1.4f) * size;
                var x = cx + MathF.Cos(a) * r;
                var z = cz + MathF.Sin(a) * r;
                var top = AddSlab(room, x, z, room.FloorAt(x, z) - 0.8f, size * rng.NextFloat(0.7f, 1.2f), rng.NextFloat(0.1f, 0.7f),
                    span);
                // A second block leaning on this one, its low end resting in it
                if (top > 0f && rng.NextFloat() < 0.55f)
                    AddSlab(room, x + rng.NextFloat(-0.4f, 0.4f) * size, z + rng.NextFloat(-0.4f, 0.4f) * size, top - 1.2f,
                        size * rng.NextFloat(0.5f, 0.8f), rng.NextFloat(0.2f, 0.9f), span);
            }
        }
    }

    // Lays one slab whose lowest corner sits at restY; returns the height of its top over its middle, or 0
    private static float AddSlab(FormRoom room, float x, float z, float restY, float halfLength, float pitch, float span)
    {
        var rng = room.Rng;
        var halfThickness = MathF.Max(0.9f, halfLength * rng.NextFloat(0.25f, 0.45f));
        var halfWidth = halfLength * rng.NextFloat(0.5f, 0.9f);
        var (sp, cp) = MathF.SinCos(pitch);
        var centerY = restY + sp * halfLength + cp * halfThickness;
        var slab = new TiltedSlab(x, centerY, z, rng.NextFloat() * MathF.Tau, pitch, halfLength, halfWidth, halfThickness, 0.35f,
            rng.NextULong());
        if (slab.HighEndY + halfThickness > room.FloorAt(x, z) + span - 2f) return 0f;
        var b = slab.Bounds;
        room.Add(new BoulderForm(new ChamberBox(b.MinX, b.MinY, b.MinZ, b.MaxX, b.MaxY, b.MaxZ), slab));
        return centerY + halfThickness / MathF.Max(cp, 0.3f);
    }
}
