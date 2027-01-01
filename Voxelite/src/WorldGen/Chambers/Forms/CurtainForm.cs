using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A hanging rock curtain: a folded sheet <paramref name="thickness"/> each side of its middle (more than a cell
/// through), bowing <paramref name="bow"/> across its heading (<paramref name="cos"/>, <paramref name="sin"/>) for
/// <paramref name="halfLength"/> each side of (<paramref name="x"/>, <paramref name="z"/>), hanging from the roof at
/// <paramref name="roofY"/> down to a hem <paramref name="hang"/> below it at its middle. Its folds wave across the sheet
/// and its hem is frayed into drips by noise, a few of them running on as long tails. Runs on up into the roof, so it is
/// rooted.
/// </summary>
internal sealed class CurtainForm(ChamberBox bounds, float x, float z, float cos, float sin, float halfLength, float bow,
    float roofY, float hang, float thickness, ulong hash) : ChamberForm(bounds)
{
    private readonly float _phase = SplitMix64.Unit(hash, 0) * MathF.Tau;
    private readonly float _foldAmplitude = 0.9f + 1.3f * SplitMix64.Unit(hash, 1);
    private readonly float _foldFrequency = 0.35f + 0.3f * SplitMix64.Unit(hash, 2);

    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var cy = y1 + 0.5f;
        if (cy < roofY - hang * 1.6f) return false;
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var u = dx * cos + dz * sin;
        if (MathF.Abs(u) > halfLength) return false;
        var share = u / halfLength;
        var v = dz * cos - dx * sin;
        var middle = bow * (1f - share * share) + _foldAmplitude * MathF.Sin(u * _foldFrequency + _phase);
        if (MathF.Abs(v - middle) > thickness) return false;
        // The hem: deepest in the middle, frayed by the noise, a few drips running on as tails
        var fray = 0.75f + 0.25f * Rough(x1, 0, z1, 2.2f, hash);
        var tail = MathF.Max(0f, Rough(x1, 0, z1, 1.6f, hash + 5) - 0.55f) * 1.6f;
        var hem = roofY - hang * (1f - 0.55f * share * share) * (fray + tail);
        return cy > hem;
    }

    /// <summary>
    /// Hangs sets of curtains round the focus: two to four near-parallel folded sheets a few blocks apart, their hems
    /// kept over head height.
    /// </summary>
    public static void PlaceDrapery(FormRoom room)
    {
        var rng = room.Rng;
        var sets = Math.Clamp((int)(room.Area / 1000f) + 1, 1, 4);
        for (var s = 0; s < sets; s++)
        {
            var (cx, cz) = s == 0 ? (room.Focus.X, room.Focus.Z) : room.NearFocus();
            var yaw = rng.NextFloat() * MathF.Tau;
            var (sin, cos) = MathF.SinCos(yaw);
            var sheets = rng.NextInt(2, 5);
            var spacing = rng.NextFloat(3f, 6f);
            var halfLength = MathF.Min(room.Main.Rz * rng.NextFloat(0.2f, 0.42f), 14f);
            if (!room.RoofFree(cx, cz, halfLength * 0.6f)) continue;
            room.TakeRoof(cx, cz, halfLength);
            for (var i = 0; i < sheets; i++)
            {
                var off = (i - (sheets - 1) * 0.5f) * spacing;
                var x = cx - sin * off + rng.NextFloat(-1f, 1f);
                var z = cz + cos * off + rng.NextFloat(-1f, 1f);
                var roof = room.RoofAt(x, z) + 1f;
                var span = roof - room.FloorAt(x, z);
                if (span < 7f) continue;
                var hang = MathF.Min(span * rng.NextFloat(0.3f, 0.6f), span - ChamberFormConfig.MinHeadroom - 1f) / 1.3f;
                var turn = yaw + rng.NextFloat(-0.25f, 0.25f);
                var reach = halfLength + 4f;
                room.Add(new CurtainForm(room.Column(x, z, reach), x, z, MathF.Cos(turn), MathF.Sin(turn),
                    halfLength * rng.NextFloat(0.7f, 1.1f), rng.NextFloat(-2f, 2f), roof, hang, rng.NextFloat(0.6f, 0.95f),
                    rng.NextULong()));
            }
        }
    }
}
