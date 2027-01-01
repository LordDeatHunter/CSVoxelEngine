using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A shard of rock grown like a crystal: a straight hexagonal prism of apothem <see cref="Radius"/> from its foot at
/// (<see cref="BaseX"/>, <see cref="BaseY"/>, <see cref="BaseZ"/>) along the unit axis (<see cref="AxisX"/>,
/// <see cref="AxisY"/>, <see cref="AxisZ"/>) for <see cref="Length"/>, ending in a six-sided point. Crisp faces, no noise:
/// it is the one form that reads as cut, not grown. Its foot runs on three radii back into the rock it springs from, so
/// it is rooted.
/// </summary>
internal sealed class ShardForm : ChamberForm
{
    private readonly float _bx, _by, _bz, _ax, _ay, _az, _r, _length;
    // Two unit vectors square to the axis and to each other: the prism's section plane
    private readonly float _e1x, _e1y, _e1z, _e2x, _e2y, _e2z;

    public ShardForm(float baseX, float baseY, float baseZ, float axisX, float axisY, float axisZ, float radius, float length)
        : base(BoxOf(baseX, baseY, baseZ, axisX, axisY, axisZ, radius, length))
    {
        (_bx, _by, _bz, _ax, _ay, _az, _r, _length) = (baseX, baseY, baseZ, axisX, axisY, axisZ, radius, length);
        // e1 = normalize(axis x up), or x if the axis is vertical; e2 = axis x e1
        var (ex, ez) = (axisZ, -axisX);
        var len = MathF.Sqrt(ex * ex + ez * ez);
        if (len < 1e-3f) (ex, ez, len) = (1f, 0f, 1f);
        (_e1x, _e1y, _e1z) = (ex / len, 0f, ez / len);
        _e2x = axisY * _e1z - axisZ * _e1y;
        _e2y = axisZ * _e1x - axisX * _e1z;
        _e2z = axisX * _e1y - axisY * _e1x;
    }

    public float BaseX => _bx;
    public float BaseY => _by;
    public float BaseZ => _bz;
    public float AxisX => _ax;
    public float AxisY => _ay;
    public float AxisZ => _az;
    public float Radius => _r;
    public float Length => _length;

    private static ChamberBox BoxOf(float bx, float by, float bz, float ax, float ay, float az, float r, float length)
    {
        var back = r * 3f;
        var pad = r * 1.2f + 1f;
        float x0 = bx - ax * back, y0 = by - ay * back, z0 = bz - az * back;
        float x1 = bx + ax * length, y1 = by + ay * length, z1 = bz + az * length;
        return new ChamberBox((int)MathF.Floor(MathF.Min(x0, x1) - pad), (int)MathF.Floor(MathF.Min(y0, y1) - pad),
            (int)MathF.Floor(MathF.Min(z0, z1) - pad), (int)MathF.Ceiling(MathF.Max(x0, x1) + pad),
            (int)MathF.Ceiling(MathF.Max(y0, y1) + pad), (int)MathF.Ceiling(MathF.Max(z0, z1) + pad));
    }

    public override bool Contains(int x, int y, int z, float siteDistance)
    {
        var px = x + 0.5f - _bx;
        var py = y + 0.5f - _by;
        var pz = z + 0.5f - _bz;
        var s = px * _ax + py * _ay + pz * _az;
        if (s > _length || s < -_r * 3f) return false;
        var qx = px - s * _ax;
        var qy = py - s * _ay;
        var qz = pz - s * _az;
        var u = qx * _e1x + qy * _e1y + qz * _e1z;
        var v = qx * _e2x + qy * _e2y + qz * _e2z;
        // The point: the section shrinks over the last 1.7 apothems, never thinner than a cell
        var r = _r * MathF.Min(1f, (_length - s) / (_r * 1.7f));
        if (r < ChamberFormConfig.MinTipRadius) return false;
        var hex = MathF.Max(MathF.Abs(v), MathF.Max(MathF.Abs(u * 0.866f + v * 0.5f), MathF.Abs(u * 0.866f - v * 0.5f)));
        return hex < r;
    }

    /// <summary>
    /// Places druses of shards round the focus: each a sheaf of three to eight prisms splaying from one root, one long
    /// and the rest shorter, some on the floor and some hanging from the roof.
    /// </summary>
    public static void PlaceDruses(FormRoom room)
    {
        var rng = room.Rng;
        var druses = Math.Clamp((int)(room.Area / 700f) + 1, 1, 6);
        for (var d = 0; d < druses; d++)
        {
            var hanging = d > 0 && rng.NextFloat() < 0.3f;
            var size = rng.NextFloat(0.6f, 1.25f) * MathF.Min(1f, room.Main.Height / 18f);
            var reach = 7f * size + 2f;
            float x, z;
            if (hanging)
            {
                (x, z) = room.NearFocus();
                if (!room.RoofFree(x, z, reach * 0.6f)) continue;
                room.TakeRoof(x, z, reach * 0.6f);
            }
            else
            {
                if (!room.TryFloorSpot(reach * 0.6f, out x, out z)) continue;
                room.TakeFloor(x, z, reach * 0.6f);
            }
            var span = room.SpanAt(x, z);
            var rootY = hanging ? room.RoofAt(x, z) + 0.5f : room.FloorAt(x, z) - 0.5f;
            var count = rng.NextInt(3, 9);
            var lean = rng.NextFloat() * MathF.Tau;
            for (var i = 0; i < count; i++)
            {
                var length = (i == 0 ? rng.NextFloat(9f, 15f) : rng.NextFloat(3.5f, 9f)) * size;
                var limit = hanging ? span - ChamberFormConfig.MinHeadroom : span - 1.5f;
                var tilt = i == 0 ? rng.NextFloat(0f, 0.35f) : rng.NextFloat(0.25f, 0.8f);
                var yaw = i == 0 ? lean : rng.NextFloat() * MathF.Tau;
                var up = MathF.Cos(tilt);
                length = MathF.Min(length, limit / MathF.Max(up, 0.3f));
                var radius = MathF.Max(0.9f, length * rng.NextFloat(0.1f, 0.16f));
                if (length < radius * 2.5f) continue;
                var (sin, cos) = MathF.SinCos(yaw);
                var across = MathF.Sin(tilt);
                var offset = rng.NextFloat(0f, 1.5f) * size;
                room.Add(new ShardForm(x + cos * offset, rootY, z + sin * offset, cos * across, hanging ? -up : up, sin * across,
                    radius, length));
            }
        }
    }
}
