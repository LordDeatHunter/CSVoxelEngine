using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A table rock: a broad cap <paramref name="capRadius"/> across and <paramref name="capThickness"/> deep, its top at
/// <paramref name="topY"/> rounded at the rim, on a neck <paramref name="neckRadius"/> thick that flares into the floor
/// at <paramref name="floorY"/> and swells under the cap. Its outline is lobed, roughened by noise and bedded. The neck
/// runs on down into the floor, so it is rooted.
/// </summary>
internal sealed class TableRockForm(ChamberBox bounds, float x, float z, float floorY, float topY, float neckRadius,
    float capRadius, float capThickness, ulong hash) : ChamberForm(bounds)
{
    private readonly float _cap = MathF.Max(capRadius, neckRadius * 2.2f) * 1.45f + 1f;

    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        if (cy > topY) return false;
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var d2 = dx * dx + dz * dz;
        if (d2 >= _cap * _cap) return false;
        var d = MathF.Sqrt(d2);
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
        radius *= lobes * (1f + 0.06f * Layer(hash, y1, 2));
        if (MathF.Abs(d - radius) < radius * 0.2f + 0.5f) radius *= 1f + 0.14f * Rough(x1, y1, z1, 3.5f, hash);
        return d < radius;
    }

    /// <summary>
    /// Places table rocks round the focus, in one of three moods: low mesas broad enough to climb onto, tall hoodoos
    /// with a cap on a thin neck, or slabs tilted on one leg (the held slabs).
    /// </summary>
    public static void PlaceTables(FormRoom room)
    {
        var rng = room.Rng;
        var mood = rng.NextInt(3);
        var count = room.Count(mood == 0 ? 0.25f : 0.4f, 1);
        for (var i = 0; i < count; i++)
        {
            var cap = MathF.Min(mood == 0 ? rng.NextFloat(4f, 8f) : rng.NextFloat(2.5f, 5.5f), room.Main.Rz * 0.35f);
            if (!room.TryFloorSpot(cap, out var x, out var z)) continue;
            var floor = room.FloorAt(x, z) - 1f;
            var span = room.SpanAt(x, z);
            if (mood == 2)
            {
                if (TryHeldSlab(room, x, z, floor, span, cap)) room.TakeFloor(x, z, cap);
                continue;
            }
            var top = floor + MathF.Min(span - 3f, mood == 0 ? rng.NextFloat(3f, 6f) : span * rng.NextFloat(0.35f, 0.65f));
            if (top - floor < 3.5f) continue;
            room.TakeFloor(x, z, cap);
            var neck = mood == 0 ? cap * rng.NextFloat(0.55f, 0.8f) : MathF.Max(0.9f, cap * rng.NextFloat(0.22f, 0.38f));
            room.Add(new TableRockForm(room.Column(x, z, MathF.Max(cap, neck * 2.2f) * 1.45f + 1f), x, z, floor, top, neck, cap,
                MathF.Min(rng.NextFloat(1.6f, 3f), (top - floor) * 0.45f), rng.NextULong()));
        }
    }

    // A slab tilted on one thin leg, its high edge under the roof
    private static bool TryHeldSlab(FormRoom room, float x, float z, float floor, float span, float cap)
    {
        var rng = room.Rng;
        var y = floor + MathF.Min(rng.NextFloat(4f, 10f), span - 4f);
        if (y - floor < 3.5f) return false;
        var halfLength = cap * rng.NextFloat(1f, 1.4f);
        var slab = new TiltedSlab(x, y, z, rng.NextFloat() * MathF.Tau, rng.NextFloat(0f, 0.3f), halfLength,
            cap * rng.NextFloat(0.5f, 0.8f), rng.NextFloat(0.8f, 1.4f), 0.3f, rng.NextULong());
        if (slab.HighEndY > room.RoofAt(x, z) - 1.5f) return false;
        room.Add(new HeldSlabForm(room.Column(x, z, halfLength + 4f), slab, floor, rng.NextFloat(0.8f, 1.5f)));
        return true;
    }
}
