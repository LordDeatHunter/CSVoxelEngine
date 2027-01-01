using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Monoliths;

/// <summary>
/// One massive freestanding rock monolith (a tower, a fin or a dome, <see cref="MonolithSites"/>): a sheer body over an
/// elliptical, lobed outline (<see cref="LobedOutline"/>) <see cref="Radius"/> across its short axis and
/// <see cref="Stretch"/> times that along (<see cref="AxisX"/>, <see cref="AxisZ"/>), rising from below
/// <see cref="BaseY"/> to a level crown at <see cref="Top"/>. The faces bulge out by up to <see cref="Bulge"/> at mid
/// height and lean <see cref="LeanX"/>, <see cref="LeanZ"/> by the crown; vertical ribs and a few clefts run down them,
/// a few ledges step the face back on one side, and every bed of rock shifts a little in or out, so the walls read as
/// streaked, weathered stone instead of a cylinder. Over the last <see cref="Shoulder"/> blocks the section rounds in as
/// a superellipse of power <see cref="ShoulderPower"/> (a tight rounded shoulder on a tower, a dome's broad curve), the
/// crown keeping a level top wide enough for trees. Round the foot a talus skirt <see cref="SkirtWidth"/> wide slopes
/// into the ground, and boulders lie scattered past it. Below <see cref="BaseY"/> the body and every boulder run on
/// straight down, so each meets any ground under it without a gap.
/// <para>A pure value: every cell is a function of the fields and <see cref="Hash"/>, so any chunk evaluates the form the
/// same way. <see cref="Bits"/> computes a column's angle-dependent sculpting once and then walks its cells.</para>
/// </summary>
internal sealed class Monolith : ISolidShape
{
    internal readonly float CenterX, CenterZ;
    internal readonly int BaseY, Top;
    internal readonly float Radius, Stretch, AxisX, AxisZ, LeanX, LeanZ, Bulge;
    internal readonly int Shoulder;
    internal readonly float ShoulderPower, SkirtWidth;
    internal readonly ulong Hash;

    private readonly LobedOutline _outline;
    private readonly int _rib1, _rib2;
    private readonly float _ribPhase1, _ribPhase2;
    private readonly Cleft[] _clefts;
    private readonly Ledge[] _ledges;
    private readonly Boulder[] _boulders;
    private readonly float _bodyReach;
    private readonly float[] _spineX, _spineZ, _bulge, _bedC, _bedS, _shoulder, _skirt;

    /// <summary>The inclusive world box of the columns the form and its boulders can cover.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box;

    private readonly record struct Cleft(float Angle, float Depth, int From, int To);

    private readonly record struct Ledge(int Y, float Angle, float Setback);

    private readonly record struct Boulder(float X, float Y, float Z, float Radius, float Squash);

    internal Monolith(float centerX, float centerZ, int baseY, int top, float radius, float stretch, float axisAngle,
        float bulge, float leanX, float leanZ, int shoulder, float shoulderPower, float skirtWidth, ulong hash,
        Func<float, float, float> ground)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        BaseY = baseY;
        Top = top;
        Radius = radius;
        Stretch = stretch;
        (AxisZ, AxisX) = MathF.SinCos(axisAngle);
        Bulge = bulge;
        LeanX = leanX;
        LeanZ = leanZ;
        Shoulder = Math.Max(2, shoulder);
        ShoulderPower = shoulderPower;
        SkirtWidth = skirtWidth;
        Hash = hash;
        _outline = new LobedOutline(hash, 20, MonolithConfig.Lobing);
        var levels = top - baseY + 1;
        (_spineX, _spineZ, _bulge, _bedC, _bedS, _shoulder, _skirt) = (new float[levels], new float[levels],
            new float[levels], new float[levels], new float[levels], new float[levels], new float[levels]);
        BuildTables();

        // Ribs about every four blocks round the perimeter: integer wave counts, so they close up round the form
        var perimeter = MathF.PI * radius * (1f + stretch);
        _rib1 = Math.Max(5, (int)MathF.Round(perimeter / 4.5f));
        _rib2 = (int)MathF.Round(_rib1 * 1.7f) + 1;
        _ribPhase1 = Unit(30) * MathF.Tau;
        _ribPhase2 = Unit(31) * MathF.Tau;

        var height = top - baseY;
        var clefts = MonolithConfig.MinClefts
                     + (int)(Unit(32) * (MonolithConfig.MaxClefts - MonolithConfig.MinClefts + 1));
        _clefts = new Cleft[Math.Min(clefts, MonolithConfig.MaxClefts)];
        for (var k = 0; k < _clefts.Length; k++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(k + 1) * 0xD1B54A32D192ED03UL);
            // Most clefts run from near the foot far up the face; a few open only high up
            var from = baseY + (int)(SplitMix64.Unit(h, 2) * height * 0.45f);
            var to = top - (int)(SplitMix64.Unit(h, 3) * height * 0.25f);
            _clefts[k] = new Cleft(SplitMix64.Unit(h, 0) * MathF.Tau,
                MathUtils.Lerp(MonolithConfig.CleftMinDepth, MonolithConfig.CleftMaxDepth, SplitMix64.Unit(h, 1)), from, to);
        }

        var ledges = (int)(Unit(33) * (MonolithConfig.MaxLedges + 1));
        _ledges = new Ledge[Math.Min(ledges, MonolithConfig.MaxLedges)];
        for (var k = 0; k < _ledges.Length; k++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x8CB92BA72F3D8DD7UL);
            // Between a fifth and two thirds of the way up, under the shoulder
            var y = baseY + (int)(MathUtils.Lerp(0.2f, 0.67f, SplitMix64.Unit(h, 0)) * height);
            _ledges[k] = new Ledge(Math.Min(y, top - Shoulder - 2), SplitMix64.Unit(h, 1) * MathF.Tau,
                MathUtils.Lerp(MonolithConfig.LedgeMinSetback, MonolithConfig.LedgeMaxSetback, SplitMix64.Unit(h, 2)));
        }

        var bulged = radius * stretch * (1f + MonolithConfig.Lobing) * (1f + bulge) + MonolithConfig.RibDepth
                     + MonolithConfig.BedJitter + 1f;
        _bodyReach = MathF.Max(bulged, radius * stretch * (1f + MonolithConfig.Lobing) + skirtWidth * 1.4f + 1f);

        var boulders = MonolithConfig.MinBoulders
                       + (int)(Unit(34) * (MonolithConfig.MaxBoulders - MonolithConfig.MinBoulders + 1));
        _boulders = new Boulder[Math.Min(boulders, MonolithConfig.MaxBoulders)];
        for (var k = 0; k < _boulders.Length; k++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            var (s, c) = MathF.SinCos(SplitMix64.Unit(h, 0) * MathF.Tau);
            var r = MathUtils.Lerp(MonolithConfig.BoulderMinRadius, MonolithConfig.BoulderMaxRadius, SplitMix64.Unit(h, 1));
            // Out past the body's outline along that heading, onto the skirt and the open ground round it
            var edge = OutlineRadius(c, s) * (1f + bulge * 0.5f);
            var d = edge + skirtWidth * 0.4f + SplitMix64.Unit(h, 2) * MonolithConfig.BoulderReach;
            var bx = centerX + c * d;
            var bz = centerZ + s * d;
            _boulders[k] = new Boulder(bx, ground(bx, bz) + r * 0.2f, bz, r, MathUtils.Lerp(0.55f, 0.85f, SplitMix64.Unit(h, 3)));
        }

        var (minX, minZ, maxX, maxZ) = (
            MathF.Min(centerX, centerX + leanX) - _bodyReach, MathF.Min(centerZ, centerZ + leanZ) - _bodyReach,
            MathF.Max(centerX, centerX + leanX) + _bodyReach, MathF.Max(centerZ, centerZ + leanZ) + _bodyReach);
        foreach (var b in _boulders)
        {
            minX = MathF.Min(minX, b.X - b.Radius - 1f);
            minZ = MathF.Min(minZ, b.Z - b.Radius - 1f);
            maxX = MathF.Max(maxX, b.X + b.Radius + 1f);
            maxZ = MathF.Max(maxZ, b.Z + b.Radius + 1f);
        }
        Box = ((int)MathF.Floor(minX), (int)MathF.Floor(minZ), (int)MathF.Ceiling(maxX), (int)MathF.Ceiling(maxZ));
    }

    /// <summary>The farthest the outline (no bulge, rib or skirt) reaches from the center, for footprint checks.</summary>
    internal float FootprintRadius => Radius * Stretch * (1f + MonolithConfig.Lobing) + SkirtWidth;

    /// <summary>The outline's radius toward unit heading (<paramref name="c"/>, <paramref name="s"/>): the ellipse times
    /// the lobes.</summary>
    internal float OutlineRadius(float c, float s)
    {
        var u = c * AxisX + s * AxisZ;
        var v = s * AxisX - c * AxisZ;
        var ellipse = 1f / MathF.Sqrt(u * u / (Radius * Radius * Stretch * Stretch) + v * v / (Radius * Radius));
        return ellipse * _outline.Factor(c, s);
    }

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds =>
        (Box.MinX, int.MinValue / 2, Box.MinZ, Box.MaxX, Top, Box.MaxZ);

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        if (y > Top || y < BaseY - 127) return false;
        var bits = Bits(x, z, y - 1);
        return (bits & (UInt128.One << 1)) != UInt128.Zero;
    }

    /// <summary>
    /// The solid cells of the form in column (x, z) as a band mask whose bit k is the cell at
    /// <paramref name="bandBase"/> + k (<see cref="Funky.FunkyColumns"/>' layout), from the cell above the base up.
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        if (x < Box.MinX || x > Box.MaxX || z < Box.MinZ || z > Box.MaxZ) return UInt128.Zero;
        var px = x + 0.5f;
        var pz = z + 0.5f;
        var bits = BoulderBits(px, pz, bandBase);

        var dx = px - CenterX;
        var dz = pz - CenterZ;
        var reach = _bodyReach + MathF.Sqrt(LeanX * LeanX + LeanZ * LeanZ);
        if (dx * dx + dz * dz >= reach * reach) return bits;

        // The column's heading from the foot's center, and everything that depends only on it
        var len = MathF.Max(1e-4f, MathF.Sqrt(dx * dx + dz * dz));
        var c = dx / len;
        var s = dz / len;
        var outline = OutlineRadius(c, s);
        var angle = MathF.Atan2(s, c);
        var rib = MonolithConfig.RibDepth * (0.6f * MathF.Cos(_rib1 * angle + _ribPhase1)
                                             + 0.4f * MathF.Cos(_rib2 * angle + _ribPhase2))
                  + 0.35f * (SplitMix64.Unit(SplitMix64.Hash(x, z, (int)Hash), 0) - 0.5f);
        var skirtShape = 0.65f + 0.7f * SplitMix64.Unit(SplitMix64.Hash(x >> 1, z >> 1, (int)(Hash >> 32)), 0);

        // Each cleft's and ledge's cut on this heading, scaled by the height tables below
        Span<float> cleftCut = stackalloc float[_clefts.Length];
        for (var k = 0; k < _clefts.Length; k++)
        {
            var arc = MathF.Abs(Wrap(angle - _clefts[k].Angle)) * outline;
            var across = arc / MonolithConfig.CleftHalfWidth;
            cleftCut[k] = arc >= MonolithConfig.CleftHalfWidth ? 0f : _clefts[k].Depth * (1f - across * across);
        }
        Span<float> ledgeCut = stackalloc float[_ledges.Length];
        for (var k = 0; k < _ledges.Length; k++)
        {
            var facing = MathF.Cos(Wrap(angle - _ledges[k].Angle));
            ledgeCut[k] = facing > 0f ? _ledges[k].Setback * facing * facing : 0f;
        }

        var to = Math.Min(Top, bandBase + 127);
        for (var y = bandBase + 1; y <= to; y++)
        {
            var level = Math.Max(0, y - BaseY);
            var ex = px - _spineX[level];
            var ez = pz - _spineZ[level];
            var d2 = ex * ex + ez * ez;

            var cut = 0f;
            for (var k = 0; k < cleftCut.Length; k++)
            {
                if (cleftCut[k] <= 0f) continue;
                var cleft = _clefts[k];
                if (y < cleft.From - 3 || y > cleft.To + 3) continue;
                // The cleft fades in over three blocks at each end, so it reads as a crack, not a slot
                cut = MathF.Max(cut, cleftCut[k] * MathF.Min(1f, MathF.Min(y - cleft.From + 3, cleft.To + 3 - y) / 3f));
            }
            for (var k = 0; k < ledgeCut.Length; k++)
                if (y > _ledges[k].Y) cut += ledgeCut[k];

            var r = (outline * _bulge[level] + rib + _bedC[level] * c + _bedS[level] * s - cut) * _shoulder[level]
                    + _skirt[level] * skirtShape;
            if (d2 < r * r) bits |= UInt128.One << (y - bandBase);
        }
        return bits;
    }

    // The height tables, one entry per level over BaseY: the spine's lean (t^1.5, so the foot stands upright and the
    // crown hangs over one side), the bulge, the bed's tilt in or out (one per BedBlocks of height, so the face steps a
    // little from bed to bed), the shoulder's superellipse (stopping short of its point, so the crown stays wide and
    // level) and the talus skirt
    private void BuildTables()
    {
        var height = Top - BaseY;
        for (var level = 0; level <= height; level++)
        {
            var t = level / (float)height;
            var lean = MathF.Pow(t, 1.5f);
            _spineX[level] = CenterX + LeanX * lean;
            _spineZ[level] = CenterZ + LeanZ * lean;
            _bulge[level] = 1f + Bulge * MathF.Sin(MathF.PI * t);
            var bed = (int)MathF.Floor((BaseY + level) / (float)MonolithConfig.BedBlocks);
            var h = Hash + (ulong)(uint)bed * 0x9E3779B97F4A7C15UL;
            _bedC[level] = MonolithConfig.BedJitter * 0.7f * (SplitMix64.Unit(h, 0) * 2f - 1f);
            _bedS[level] = MonolithConfig.BedJitter * 0.7f * (SplitMix64.Unit(h, 1) * 2f - 1f);
            var over = level - (height - Shoulder);
            if (over > 0)
            {
                var u = 0.9f * over / Shoulder;
                _shoulder[level] = MathF.Pow(1f - MathF.Pow(u, ShoulderPower), 1f / ShoulderPower);
            }
            else _shoulder[level] = 1f;
            var k = MathF.Max(0f, 1f - level / MonolithConfig.SkirtHeight);
            _skirt[level] = SkirtWidth * k * k;
        }
    }

    private UInt128 BoulderBits(float px, float pz, int bandBase)
    {
        var bits = UInt128.Zero;
        foreach (var b in _boulders)
        {
            var dx = px - b.X;
            var dz = pz - b.Z;
            var flat2 = dx * dx + dz * dz;
            var r2 = b.Radius * b.Radius;
            if (flat2 >= r2) continue;
            // Under its middle a boulder runs straight down to whatever ground is there; over it, a squashed dome
            var rise = MathF.Sqrt(r2 - flat2) * b.Squash;
            var top = (int)MathF.Floor(b.Y + rise);
            var to = Math.Min(top, bandBase + 127);
            for (var y = bandBase + 1; y <= to; y++) bits |= UInt128.One << (y - bandBase);
        }
        return bits;
    }

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    private float Unit(int index) => SplitMix64.Unit(Hash, index);
}
