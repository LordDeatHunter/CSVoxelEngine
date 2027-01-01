using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// Rimstone terraces on a chamber's floor at <paramref name="floorY"/>: shelves climbing in <paramref name="steps"/>
/// steps of <paramref name="stepHeight"/> toward (<paramref name="x"/>, <paramref name="z"/>), a point at or past the
/// wall, each <paramref name="stepWidth"/> deep, the lowest starting <paramref name="reach"/> from it. Each shelf's edge
/// wanders with the noise and carries a raised rim a block high, so the shelves hold shallow pools behind their dams
/// like flowstone and never read as stairs. Solid all the way down, so it is rooted.
/// </summary>
internal sealed class TerraceForm(ChamberBox bounds, float x, float z, float floorY, float reach, float stepWidth,
    float stepHeight, int steps, bool rims, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        if (cy > floorY + steps * stepHeight + 1f) return false;
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var d = MathF.Sqrt(dx * dx + dz * dz);
        if (d > reach + 4f) return false;
        // How far in from the lowest edge, the edge wandering in lobes
        var depth = reach - d + 2.2f * Rough(x1, 0, z1, 6f, hash) + 0.8f * Rough(x1, 0, z1, 2.5f, hash + 3);
        if (depth <= 0f) return false;
        var level = MathF.Min(MathF.Floor(depth / stepWidth) + 1f, steps);
        var surface = floorY + level * stepHeight;
        if (cy < surface) return true;
        // The rim: a dam a block high along each shelf's outer edge
        var within = depth - (level - 1f) * stepWidth;
        return rims && level < steps + 0.5f && within < 1.1f && cy < surface + 1f;
    }

    /// <summary>
    /// Places one or two flights of terraces climbing toward the wall behind the focus, each kept off the passages'
    /// lanes so no mouth is buried.
    /// </summary>
    public static void PlaceFlights(FormRoom room)
    {
        var rng = room.Rng;
        var flights = room.Main.Rx >= 22f && rng.NextFloat() < 0.5f ? 2 : 1;
        var rims = rng.NextFloat() < 0.7f;
        var baseAngle = MathF.Atan2(room.Focus.Z - room.Main.Z, room.Focus.X - room.Main.X);
        for (var f = 0; f < flights; f++)
        {
            var steps = rng.NextInt(2, 6);
            var stepWidth = MathF.Min(rng.NextFloat(2.5f, 5.5f), room.Main.Rz * 0.6f / steps);
            var stepHeight = MathF.Min(rng.NextFloat(1f, 2.2f), room.Main.Height * 0.35f / steps);
            if (stepWidth < 2f || stepHeight < 1f) continue;
            stepHeight = MathF.Round(stepHeight);
            // The flight climbs toward a point just past the wall, at a heading whose wall is free of passage mouths
            for (var tries = 0; tries < 6; tries++)
            {
                var angle = baseAngle + f * MathF.PI + rng.NextFloat(-0.8f, 0.8f);
                var (wx, wz) = room.AtShare(angle - MathF.Atan2(room.Main.Sin, room.Main.Cos), 1f);
                var dx = wx - room.Main.X;
                var dz = wz - room.Main.Z;
                var len = MathF.Max(MathF.Sqrt(dx * dx + dz * dz), 1f);
                var x = wx + dx / len * 2f;
                var z = wz + dz / len * 2f;
                var reach = steps * stepWidth + rng.NextFloat(2f, 6f);
                if (Blocked(room, x, z, reach)) continue;
                room.TakeFloor(x, z, reach * 0.8f);
                room.Add(new TerraceForm(room.Column(x, z, reach + 5f), x, z, room.FloorAt(x, z) - 0.5f, reach, stepWidth,
                    stepHeight, steps, rims, rng.NextULong()));
                break;
            }
        }
    }

    // A flight must not bury a passage's mouth nor spill into a drop
    private static bool Blocked(FormRoom room, float x, float z, float reach)
    {
        for (var i = 0; i < 8; i++)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / 8f);
            for (var k = 1; k <= 3; k++)
            {
                var px = x + c * reach * k / 3f;
                var pz = z + s * reach * k / 3f;
                if (room.ShareAt(px, pz) > 1.2f) continue;
                if (room.OnLane(px, pz, 2f) || room.NearShaft(px, pz, 3f)) return true;
            }
        }
        return false;
    }
}
