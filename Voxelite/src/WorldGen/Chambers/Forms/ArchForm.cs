using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A natural arch standing on a chamber's floor: the surface's arch rib (<see cref="ArchRib"/>, bedded and lumpy), its
/// legs running straight down into the floor, so it is rooted.
/// </summary>
internal sealed class ArchForm(ChamberBox bounds, ArchRib rib) : ChamberForm(bounds)
{
    public override bool Contains(int x, int y, int z, float siteDistance) => rib.Contains(x, y, z);

    /// <summary>
    /// Places one to four arches round the focus: freestanding ones, a row of them in step (a broken arcade), or one
    /// leaning against the wall with its far foot in it like a buttress; each leaves a walk under its crown.
    /// </summary>
    public static void PlaceArches(FormRoom room)
    {
        var rng = room.Rng;
        var main = room.Main;
        var count = Math.Clamp((int)(main.Rx / 12f) + rng.NextInt(2), 1, 4);
        var placed = 0;
        var inStep = count > 1 && rng.NextFloat() < 0.4f;
        var stepYaw = rng.NextFloat() * MathF.Tau;
        for (var i = 0; i < count * 3 && placed < count; i++)
        {
            var buttress = !inStep && rng.NextFloat() < 0.3f;
            var halfSpan = MathF.Max(3.5f, main.Rz * rng.NextFloat(0.18f, 0.4f));
            float x, z, yaw;
            if (buttress)
            {
                // Its far foot buried in the wall: the arch springs out of it across the floor
                (x, z) = room.Point(0.75f, 0.85f);
                yaw = MathF.Atan2(z - main.Z, x - main.X);
            }
            else
            {
                (x, z) = inStep && placed > 0
                    ? (room.Focus.X + MathF.Cos(stepYaw + MathF.PI / 2f) * (placed - (count - 1) * 0.5f) * (halfSpan + 3f) * 1.4f,
                        room.Focus.Z + MathF.Sin(stepYaw + MathF.PI / 2f) * (placed - (count - 1) * 0.5f) * (halfSpan + 3f) * 1.4f)
                    : room.NearFocus();
                yaw = inStep ? stepYaw : rng.NextFloat() * MathF.Tau;
            }
            var floor = (int)MathF.Floor(room.FloorAt(x, z)) - 1;
            var span = room.RoofAt(x, z) - floor;
            var crown = rng.NextFloat(1.3f, 2.6f);
            var rise = MathF.Min(span * rng.NextFloat(0.4f, 0.7f), span - crown * 1.4f - 2f);
            if (rise < ChamberFormConfig.MinHeadroom + crown) continue;
            var (sin, cos) = MathF.SinCos(yaw);
            var foot = crown * 1.6f;
            // Both feet stand on free floor (a buttress's far foot is in the wall, so only its near one is tested)
            var nearX = x - cos * halfSpan;
            var nearZ = z - sin * halfSpan;
            if (!room.FloorFree(nearX, nearZ, foot, 0.97f, 0f)) continue;
            if (!buttress && !room.FloorFree(x + cos * halfSpan, z + sin * halfSpan, foot, 0.97f, 0f)) continue;
            room.TakeFloor(nearX, nearZ, foot);
            if (!buttress) room.TakeFloor(x + cos * halfSpan, z + sin * halfSpan, foot);
            var rib = new ArchRib(x, z, cos, sin, floor, halfSpan, rise, foot, crown, rng.NextFloat(1.8f, 3.2f),
                rng.NextFloat(1.4f, 2.6f), rng.NextFloat(-0.25f, 0.25f), rng.NextULong());
            var b = rib.Bounds;
            room.Add(new ArchForm(new ChamberBox(b.MinX, room.Box.MinY, b.MinZ, b.MaxX, Math.Min(b.MaxY, room.Box.MaxY), b.MaxZ), rib));
            placed++;
        }
    }
}
