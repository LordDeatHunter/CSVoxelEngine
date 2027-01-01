using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// The sinkhole theme: no rock left standing but a drop dug through the floor to a lower room, kept over the barrier: a
/// round shaft, or a rift of overlapping shafts strung along a line over a long low room. It is placed before every
/// other theme, so the forms after it keep clear of the hole.
/// </summary>
internal static class SinkholeDrop
{
    /// <summary>Digs the drop near the focus, or nothing if the lower room would reach the barrier.</summary>
    public static void Place(FormRoom room)
    {
        var rng = room.Rng;
        var (x, z) = room.NearFocus();
        if (room.ShareAt(x, z) > 0.55f || room.OnLane(x, z, 5f)) (x, z) = room.Point(0f, 0.35f);
        var top = room.FloorAt(x, z) + 1f;
        var depth = rng.NextFloat(10f, 26f);
        var floor = MathF.Floor(top - depth);
        if (floor - ChamberConfig.MaxScree - 2f <= WorldGenerationConfig.BarrierTopY + ChamberConfig.BarrierMargin) return;
        var height = rng.NextFloat(4f, 8f);
        var yaw = rng.NextFloat() * MathF.Tau;
        var (sin, cos) = MathF.SinCos(yaw);
        var rift = room.Main.Rx >= 16f && rng.NextFloat() < 0.45f;
        var radius = rng.NextFloat(5f, 9f);
        room.AddDrop(Shaft(rng, x, z, top, floor, rift ? rng.NextFloat(2.2f, 3.2f) : rng.NextFloat(2.5f, 4.5f)),
            new ChamberDome(x, floor, z, rift ? radius * 1.6f : radius, radius * rng.NextFloat(0.7f, 1f), height, cos, sin,
                0f, 0f, 0f, 0f, rng.NextFloat(0.5f, 2f)));
        if (!rift) return;

        // The rift: more shafts strung along the lower room's long axis, each a little off the line
        var count = rng.NextInt(2, 4);
        for (var i = 1; i <= count; i++)
        {
            var step = (i % 2 == 1 ? 1f : -1f) * ((i + 1) / 2) * rng.NextFloat(3f, 4.5f);
            var sx = x + cos * step - sin * rng.NextFloat(-1f, 1f);
            var sz = z + sin * step + cos * rng.NextFloat(-1f, 1f);
            if (room.ShareAt(sx, sz) > 0.7f || room.OnLane(sx, sz, 4f)) continue;
            room.AddShaft(Shaft(rng, sx, sz, room.FloorAt(sx, sz) + 1f, floor, rng.NextFloat(1.8f, 3f)));
        }
    }

    private static ChamberShaft Shaft(SplitMix64 rng, float x, float z, float top, float floor, float radius)
    {
        var driftYaw = rng.NextFloat() * MathF.Tau;
        var drift = rng.NextFloat(0f, 0.1f);
        return new ChamberShaft(x, z, top, floor + 1f, radius, MathF.Cos(driftYaw) * drift, MathF.Sin(driftYaw) * drift);
    }
}
