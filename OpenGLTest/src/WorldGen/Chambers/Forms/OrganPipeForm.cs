using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A cluster of basalt columns: hexagonal columns of apothem <paramref name="apothem"/> packed on a hex grid turned by
/// <paramref name="yaw"/> round (<paramref name="x"/>, <paramref name="z"/>), filling a ragged patch
/// <paramref name="radius"/> across. Each column stands to its own whole-block height, tallest near the middle
/// (<paramref name="peak"/>) and stepping down toward the edge, its top cell bevelled so neighbors read apart: the
/// organ pipes, or the causeway of a lava cave. Standing on the floor at <paramref name="baseY"/>, or hanging from the
/// roof there when <paramref name="hanging"/>. Solid on into the rock, so it is rooted.
/// </summary>
internal sealed class OrganPipeForm(ChamberBox bounds, float x, float z, float baseY, float radius, float apothem,
    float peak, float yaw, bool hanging, ulong hash) : ChamberForm(bounds)
{
    private readonly float _cos = MathF.Cos(yaw), _sin = MathF.Sin(yaw);
    private readonly float _size = apothem * 2f / MathF.Sqrt(3f);

    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        var h = hanging ? baseY - cy : cy - baseY;
        if (h > peak + 1f) return false;
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        if (dx * dx + dz * dz > (radius + _size) * (radius + _size)) return false;
        var u = dx * _cos + dz * _sin;
        var v = dz * _cos - dx * _sin;

        // The column holding the cell: the nearest hex center (pointy-top axial coordinates, cube-rounded)
        var fq = (0.57735f * u - v / 3f) / _size;
        var fr = (2f / 3f * v) / _size;
        var fs = -fq - fr;
        var q = MathF.Round(fq);
        var r = MathF.Round(fr);
        var s = MathF.Round(fs);
        var eq = MathF.Abs(q - fq);
        var er = MathF.Abs(r - fr);
        var es = MathF.Abs(s - fs);
        if (eq > er && eq > es) q = -r - s;
        else if (er > es) r = -q - s;
        var colU = _size * 1.7320508f * (q + r * 0.5f);
        var colV = _size * 1.5f * r;
        var dc = MathF.Sqrt(colU * colU + colV * colV);
        var colHash = SplitMix64.Mix(hash ^ ((ulong)(uint)(int)q << 32 | (uint)(int)r));
        // A ragged patch: each column at the edge stands or not by its own roll
        if (dc > radius * (0.7f + 0.45f * SplitMix64.Unit(colHash, 0))) return false;
        var share = dc / radius;
        var height = MathF.Floor(peak * (1f - 0.75f * share * share) * (0.55f + 0.45f * SplitMix64.Unit(colHash, 1)));
        if (height < 1f) height = 1f;
        if (h >= height) return false;
        if (h < height - 1f) return true;
        // The top cell: bevelled in from the column's edge, so the joints between columns show
        var lu = u - colU;
        var lv = v - colV;
        var hex = MathF.Max(MathF.Abs(lu), MathF.Max(MathF.Abs(lu * 0.5f + lv * 0.866f), MathF.Abs(lu * 0.5f - lv * 0.866f)));
        return hex < apothem - 0.45f;
    }

    /// <summary>
    /// Places one to three column clusters round the focus: a causeway of low steps or a tall organ, and now and then a
    /// cluster hanging from the roof.
    /// </summary>
    public static void PlaceClusters(FormRoom room)
    {
        var rng = room.Rng;
        var count = Math.Clamp((int)(room.Area / 1100f) + 1, 1, 3);
        var apothem = rng.NextFloat(0.9f, 1.6f);
        for (var i = 0; i < count; i++)
        {
            var radius = MathF.Min(room.Main.Rz * rng.NextFloat(0.2f, 0.4f), 12f);
            var hanging = i > 0 && rng.NextFloat() < 0.3f;
            float x, z;
            if (hanging)
            {
                (x, z) = room.NearFocus();
                if (!room.RoofFree(x, z, radius)) continue;
                room.TakeRoof(x, z, radius);
            }
            else
            {
                if (!room.TryFloorSpot(radius, out x, out z)) continue;
                room.TakeFloor(x, z, radius);
            }
            var span = room.SpanAt(x, z);
            var tall = rng.NextFloat() < 0.5f;
            var peak = MathF.Min(tall ? rng.NextFloat(7f, 15f) : rng.NextFloat(2.5f, 6f),
                hanging ? span - ChamberFormConfig.MinHeadroom - 1f : span - 3f);
            if (peak < 2f) continue;
            var baseY = hanging ? MathF.Floor(room.RoofAt(x, z)) + 1f : MathF.Floor(room.FloorAt(x, z)) - 1f;
            var reach = radius * 1.15f + apothem * 2f + 1f;
            var box = new ChamberBox((int)MathF.Floor(x - reach), (int)(hanging ? baseY - peak - 2f : room.Box.MinY),
                (int)MathF.Floor(z - reach), (int)MathF.Ceiling(x + reach), (int)(hanging ? room.Box.MaxY : baseY + peak + 2f),
                (int)MathF.Ceiling(z + reach));
            room.Add(new OrganPipeForm(box, x, z, baseY, radius, apothem, peak + 1f, rng.NextFloat() * MathF.Tau, hanging,
                rng.NextULong()));
        }
    }
}
