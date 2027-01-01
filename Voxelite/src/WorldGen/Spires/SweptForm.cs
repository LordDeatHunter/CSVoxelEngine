using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Spires;

/// <summary>
/// One sculpted rock form: an elliptical section swept up a spine from its base (<see cref="BaseX"/>,
/// <see cref="BaseY"/>, <see cref="BaseZ"/>) to <see cref="Height"/> blocks above it. At height share t the spine has
/// leaned <c>t^Curve</c> of the way to (<see cref="LeanX"/>, <see cref="LeanZ"/>), so a curve over 1 keeps the body
/// upright and sweeps the top out over the ground (an overhang); the radius narrows from <see cref="BaseRadius"/> to
/// <see cref="TipRadius"/> as <c>(1 - t)^Taper</c> and is stretched along the unit axis (<see cref="AxisX"/>,
/// <see cref="AxisZ"/>) by a factor running from <see cref="BaseStretch"/> at the foot to <see cref="Stretch"/> at the
/// top (a horn rises round and ends in a blade); round the spine a circular <see cref="Skirt"/> widens the foot (the
/// hill the form rises from) and fades as <c>(1 - t)^SkirtPower</c>.
/// Every <see cref="SpireConfig.LedgeBlocks"/> of height a ledge rolls a radius jitter (a stepped face), and two- and
/// three-lobed bulges blend between ledges, so the section is never a plain ellipse. Below the base the foot runs on
/// straight down. The top is cut flat at <see cref="Top"/>, which a wide tip reads as a mesa and a thin one as a point.
/// A pure value: every cell is a function of the fields and <see cref="Hash"/>, so any chunk evaluates any form the
/// same way. Shared shape code, not tied to the spires' placement.
/// </summary>
internal readonly record struct SweptForm(float BaseX, float BaseZ, int BaseY, int Height, float LeanX, float LeanZ,
    float Curve, float BaseRadius, float TipRadius, float Taper, float Skirt, float AxisX, float AxisZ, float BaseStretch,
    float Stretch, ulong Hash) : ISolidShape
{
    /// <summary>The highest solid cell's y.</summary>
    internal int Top => BaseY + Height;

    /// <summary>The widest any section can reach from its spine: the skirt or the stretched core, fully bulged.</summary>
    internal float MaxRadius =>
        BaseRadius * MathF.Max(1f + Skirt, MathF.Max(1f, MathF.Max(BaseStretch, Stretch)))
        * (1f + SpireConfig.LobeAmplitude + SpireConfig.LedgeJitter);

    /// <summary>The inclusive world box of the columns the form can cover.</summary>
    internal (int MinX, int MinZ, int MaxX, int MaxZ) Box
    {
        get
        {
            var r = MaxRadius + 1f;
            return ((int)MathF.Floor(MathF.Min(BaseX, BaseX + LeanX) - r), (int)MathF.Floor(MathF.Min(BaseZ, BaseZ + LeanZ) - r),
                (int)MathF.Ceiling(MathF.Max(BaseX, BaseX + LeanX) + r), (int)MathF.Ceiling(MathF.Max(BaseZ, BaseZ + LeanZ) + r));
        }
    }

    /// <inheritdoc />
    /// <remarks>Below its base the foot runs on straight down, so the box has no floor.</remarks>
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var (minX, minZ, maxX, maxZ) = Box;
            return (minX, int.MinValue / 2, minZ, maxX, Top, maxZ);
        }
    }

    /// <summary>Whether the column (x, z) lies in <see cref="Box"/>.</summary>
    internal bool MayCover(int x, int z)
    {
        var (minX, minZ, maxX, maxZ) = Box;
        return x >= minX && x <= maxX && z >= minZ && z <= maxZ;
    }

    /// <summary>The spine's center at height share <paramref name="t"/>.</summary>
    internal (float X, float Z) SpineAt(float t)
    {
        var s = MathF.Pow(t, Curve);
        return (BaseX + LeanX * s, BaseZ + LeanZ * s);
    }

    /// <summary>Whether the cell (x, y, z) is solid rock of this form.</summary>
    public bool Contains(int x, int y, int z)
    {
        if (y > Top) return false;
        var t = y <= BaseY ? 0f : (y - BaseY) / (float)Height;
        var (cx, cz) = SpineAt(t);
        var dx = x + 0.5f - cx;
        var dz = z + 0.5f - cz;
        var plain2 = dx * dx + dz * dz;
        var rest = 1f - t;
        var core = TipRadius + (BaseRadius - TipRadius) * MathF.Pow(rest, Taper);
        var skirt = core + Skirt * BaseRadius * MathF.Pow(rest, SpireConfig.SkirtPower);
        var stretch = MathUtils.LerpUnclamped(BaseStretch, Stretch, t);
        var bulge = 1f + SpireConfig.LobeAmplitude + SpireConfig.LedgeJitter;
        var reach = MathF.Max(skirt, core * MathF.Max(1f, stretch)) * bulge;
        if (plain2 >= reach * reach) return false;

        var u = (dx * AxisX + dz * AxisZ) / stretch;
        var v = dz * AxisX - dx * AxisZ;
        var d2 = u * u + v * v;
        // One sculpting for both, read in the core's frame, so the skirt's ledges line up with the body's
        var sculpt = Sculpt(y, u, v, d2);
        return d2 < Squared(core * sculpt) || plain2 < Squared(skirt * sculpt);
    }

    /// <summary>
    /// The solid cells of the form in column (x, z) as a band mask whose bit k is the cell at
    /// <paramref name="bandBase"/> + k (<see cref="Funky.FunkyColumns"/>' layout), from the cell above the base up.
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        var bits = UInt128.Zero;
        var top = Math.Min(Top, bandBase + 127);
        for (var y = bandBase + 1; y <= top; y++)
            if (Contains(x, y, z)) bits |= UInt128.One << (y - bandBase);
        return bits;
    }

    // The section's radius factor at height y and in-section direction (u, v): the ledge's jitter (constant along the
    // ledge, so the faces step) times the lobes, blended smoothly from one ledge to the next
    private float Sculpt(int y, float u, float v, float d2)
    {
        if (d2 <= 1e-6f) return 1f;
        var ledge = (int)MathF.Floor((y - BaseY) / (float)SpireConfig.LedgeBlocks);
        var f = MathUtils.SmoothStep(0f, 1f, ((y - BaseY) - ledge * SpireConfig.LedgeBlocks) / (float)SpireConfig.LedgeBlocks);
        var inv = 1f / d2;
        var cos2 = (u * u - v * v) * inv;
        var sin2 = 2f * u * v * inv;
        var len = MathF.Sqrt(d2);
        var cos1 = u / len;
        var sin1 = v / len;
        // cos 3a and sin 3a from cos a and sin a
        var cos3 = cos1 * (4f * cos1 * cos1 - 3f);
        var sin3 = sin1 * (3f - 4f * sin1 * sin1);
        var lobe = MathUtils.LerpUnclamped(Lobe(ledge, cos2, sin2, cos3, sin3), Lobe(ledge + 1, cos2, sin2, cos3, sin3), f);
        var jitter = (Unit(ledge, 0) * 2f - 1f) * SpireConfig.LedgeJitter;
        return 1f + jitter + lobe;
    }

    private float Lobe(int ledge, float cos2, float sin2, float cos3, float sin3)
    {
        var a2 = Unit(ledge, 1) * 2f - 1f;
        var b2 = Unit(ledge, 2) * 2f - 1f;
        var a3 = Unit(ledge, 3) * 2f - 1f;
        var b3 = Unit(ledge, 4) * 2f - 1f;
        // Each pair spans at most sqrt 2 in amplitude, so the sum stays under LobeAmplitude (Box and Contains rely on it)
        return SpireConfig.LobeAmplitude * 0.35f * (a2 * cos2 + b2 * sin2 + a3 * cos3 + b3 * sin3);
    }

    private float Unit(int ledge, int index) => SplitMix64.Unit(Hash + (ulong)(uint)ledge * 0x9E3779B97F4A7C15UL, index);

    private static float Squared(float v) => v * v;
}
