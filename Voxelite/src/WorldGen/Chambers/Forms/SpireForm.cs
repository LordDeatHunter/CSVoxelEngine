using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A great stalagmite or stalactite: a cone <paramref name="radius"/> at its foot on <paramref name="baseY"/> with concave
/// flanks and a skirt where it meets the rock, tapering <paramref name="height"/> to a tip no thinner than a cell,
/// leaning by (<paramref name="leanX"/>, <paramref name="leanZ"/>) per block; standing on the floor, or hanging from the
/// roof when <paramref name="hanging"/>. Its outline is roughened by noise and bedded. Its foot runs on into the floor
/// (or the roof), so it is rooted.
/// </summary>
internal sealed class SpireForm(ChamberBox bounds, float x, float z, float baseY, float radius, float height,
    bool hanging, float leanX, float leanZ, ulong hash) : ChamberForm(bounds)
{
    private readonly float _cap = radius * 1.75f + 1f;

    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        var h = hanging ? baseY - cy : cy - baseY;
        if (h >= height) return false;
        var hc = MathF.Max(h, 0f);
        var dx = x1 + 0.5f - x - leanX * hc;
        var dz = z1 + 0.5f - z - leanZ * hc;
        var d2 = dx * dx + dz * dz;
        if (d2 >= _cap * _cap) return false;
        var t = hc / height;
        var r = radius * MathF.Pow(1f - t, 1.35f) * (1f + 0.55f * MathF.Exp(-hc / 1.5f));
        if (r < ChamberFormConfig.MinTipRadius) return false;
        r *= 1f + 0.16f * Rough(x1, y1, z1, 3.5f, hash) + 0.06f * Layer(hash, y1, 2);
        return d2 < r * r;
    }

    /// <summary>
    /// Places a field of great stalagmites and stalactites round the focus in clusters: in each one a tall spire with
    /// lesser ones round it, every height from a stub to most of the room, some hanging from the roof right over a
    /// standing one with a gap between their tips. <paramref name="hangShare"/> is the share that hang.
    /// </summary>
    public static void PlaceField(FormRoom room, float hangShare)
    {
        var rng = room.Rng;
        var clusters = Math.Clamp((int)(room.Area / 900f) + 1, 1, 5);
        var stubby = rng.NextFloat() < 0.35f;
        for (var c = 0; c < clusters; c++)
        {
            var (cx, cz) = c == 0 ? (room.Focus.X, room.Focus.Z) : room.NearFocus();
            var count = rng.NextInt(3, 8);
            for (var i = 0; i < count; i++)
            {
                var spread = 2f + i * 1.6f;
                var a = rng.NextFloat() * MathF.Tau;
                var x = cx + MathF.Cos(a) * spread * rng.NextFloat(0.5f, 1f);
                var z = cz + MathF.Sin(a) * spread * rng.NextFloat(0.5f, 1f);
                var span = room.SpanAt(x, z);
                if (span < 6f) continue;
                // The first of a cluster is its tall one; the rest fall away in height
                var share = i == 0 ? rng.NextFloat(0.45f, 0.8f) : rng.NextFloat(0.1f, 0.55f) * (stubby ? 0.6f : 1f);
                var hanging = rng.NextFloat() < hangShare;
                TryPlace(room, x, z, span * share, hanging, rng.NextFloat(0.2f, 0.32f));
                // A pair about to meet: a stalactite right over a stalagmite, their tips a block or three apart
                if (!hanging && share > 0.25f && rng.NextFloat() < 0.3f)
                    TryPlace(room, x, z, span * (1f - share) - rng.NextFloat(1f, 3.5f), true, rng.NextFloat(0.18f, 0.28f), paired: true);
            }
        }
    }

    /// <summary>Places one spire of <paramref name="height"/>, its foot <paramref name="thickness"/> of its height across.</summary>
    public static bool TryPlace(FormRoom room, float x, float z, float height, bool hanging, float thickness, bool paired = false)
    {
        var rng = room.Rng;
        if (height < 2.5f) return false;
        var radius = MathF.Max(1f, height * thickness);
        var span = room.SpanAt(x, z);
        if (hanging && !paired && span - height < ChamberFormConfig.MinHeadroom) height = span - ChamberFormConfig.MinHeadroom;
        if (height < 2.5f) return false;
        var foot = radius * 1.4f;
        if (hanging ? !room.RoofFree(x, z, foot, 0.5f) : !room.FloorFree(x, z, foot, 0.92f, 0.8f)) return false;
        if (hanging) room.TakeRoof(x, z, foot);
        else room.TakeFloor(x, z, foot);
        var leanYaw = rng.NextFloat() * MathF.Tau;
        var lean = rng.NextFloat(0f, 0.08f);
        var baseY = hanging ? room.RoofAt(x, z) + 1f : room.FloorAt(x, z) - 1f;
        room.Add(new SpireForm(room.Column(x, z, radius * 1.75f + lean * height + 2f), x, z, baseY, radius, height + 1f, hanging,
            MathF.Cos(leanYaw) * lean, MathF.Sin(leanYaw) * lean, rng.NextULong()));
        return true;
    }
}
