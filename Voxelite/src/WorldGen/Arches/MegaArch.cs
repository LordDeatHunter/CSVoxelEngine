using System;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// One mega arch: a thick, rugged roof slab held up by a row of legs along a horizontal axis, with open arches between
/// them (<see cref="MegaArchSites"/> decides where one stands, <see cref="MegaArchLayout"/> rolls its shape). The legs
/// are <see cref="SweptForm"/>s (the spires' shape code: wider at the foot, stepped and lobed faces) standing on their
/// own floor and reaching <see cref="MegaArchConfig.PillarOverlap"/> into the roof; one end leg may run on past the
/// roof's top into a spire leg. The roof follows its <see cref="Row"/>: its center line wanders off the axis with the
/// legs, its deck lifts and drops over each leg and slopes along the axis, and each span vaults up to its own crown
/// with its own soffit curve. It is one cell run per column, between that underside and a top that wears the site's
/// <see cref="MegaArchTop"/> profile and a blocky, stepped noise; toward its rounded rim the top drops and the
/// underside lifts, so the slab's edge is rounded. A pure value: every cell is a function of the fields and
/// <see cref="Hash"/>, so any chunk evaluates it the same.
/// </summary>
internal sealed class MegaArch
{
    /// <summary>The arch's center and its unit axis (the row of legs runs along it).</summary>
    internal readonly float CenterX, CenterZ, AxisX, AxisZ;

    /// <summary>The size roll, 0 (the smallest) to 1 (the largest).</summary>
    internal readonly float Size;

    /// <summary>Whether it stands in water (a sea or a lake) rather than on land.</summary>
    internal readonly bool Wet;

    /// <summary>The water's level, or on land the highest ground under the roof: the arches' clearance is measured from it.</summary>
    internal readonly int FloorY;

    /// <summary>The site's crown height before the per-span rise, the deck's lift and its slope (see <see cref="SpanCrownY"/>).</summary>
    internal readonly int CrownY;

    internal readonly SweptForm[] Pillars;

    /// <summary>The legs' positions along the axis, the roof's wandering center line, the deck's lift and the spans.</summary>
    internal readonly MegaArchRow Row;

    /// <summary>The roof's proportions and top profile.</summary>
    internal readonly MegaArchRoof Roof;

    /// <summary>Which vines hang on it and how densely (0..1).</summary>
    internal readonly MegaArchVineKind Vines;

    internal readonly float VineDensity;

    private readonly float _roofMinU, _roofMaxU, _baseUnder, _roofTop;
    internal readonly ulong Hash;

    /// <summary>The inclusive world box of every column a cell can stand in.</summary>
    internal readonly int MinX, MinZ, MaxX, MaxZ;

    /// <summary>The highest cell any column can hold.</summary>
    internal readonly int Top;

    internal MegaArch(float centerX, float centerZ, float axisX, float axisZ, float size, bool wet, int floorY,
        int crownY, SweptForm[] pillars, MegaArchRow row, float roofMinU, float roofMaxU, MegaArchRoof roof,
        MegaArchVineKind vines, float vineDensity, ulong hash)
    {
        (CenterX, CenterZ, AxisX, AxisZ, Size, Wet, FloorY, CrownY) =
            (centerX, centerZ, axisX, axisZ, size, wet, floorY, crownY);
        (Pillars, Row, Roof, Vines, VineDensity) = (pillars, row, roof, vines, vineDensity);
        (_roofMinU, _roofMaxU, Hash) = (roofMinU, roofMaxU, hash);
        _baseUnder = crownY - (crownY - floorY) * MegaArchConfig.CrownRiseShare;
        _roofTop = crownY + roof.Thickness;
        Top = (int)MathF.Ceiling(_roofTop + row.MaxLift(roofMinU, roofMaxU) + roof.Dome
                                 + roof.Bump * MegaArchConfig.TopBump + MegaArchConfig.TopDetail) + 1;

        // The roof's box: its corners along the axis and across it at the widest wobble, off the wandering line
        var halfLength = MathF.Max(MathF.Abs(roofMinU), MathF.Abs(roofMaxU));
        var wander = 0f;
        foreach (var u in row.U) wander = MathF.Max(wander, MathF.Abs(row.LineAt(u)));
        var across = roof.HalfWidth * (1f + MegaArchConfig.WidthWobble) + wander + 1f;
        var ex = MathF.Abs(AxisX) * halfLength + MathF.Abs(AxisZ) * across;
        var ez = MathF.Abs(AxisZ) * halfLength + MathF.Abs(AxisX) * across;
        MinX = (int)MathF.Floor(centerX - ex);
        MinZ = (int)MathF.Floor(centerZ - ez);
        MaxX = (int)MathF.Ceiling(centerX + ex);
        MaxZ = (int)MathF.Ceiling(centerZ + ez);
        foreach (var pillar in pillars)
        {
            var (a, b, c, d) = pillar.Box;
            MinX = Math.Min(MinX, a);
            MinZ = Math.Min(MinZ, b);
            MaxX = Math.Max(MaxX, c);
            MaxZ = Math.Max(MaxZ, d);
            Top = Math.Max(Top, pillar.Top);
        }
    }

    /// <summary>Whether the arch's box meets the inclusive world box.</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;

    /// <summary>The middle of span <paramref name="arch"/> (between two neighboring legs, on the roof's center line), in world space.</summary>
    internal (float X, float Z) ArchMid(int arch)
    {
        var u = Row.MidU(arch);
        var v = Row.LineAt(u);
        return (CenterX + AxisX * u - AxisZ * v, CenterZ + AxisZ * u + AxisX * v);
    }

    /// <summary>How many arches (spans between two legs) the row has.</summary>
    internal int Arches => Row.Spans;

    /// <summary>The underside's height at the middle of span <paramref name="arch"/>, before the blocky jitter.</summary>
    internal int SpanCrownY(int arch)
    {
        var u = Row.MidU(arch);
        return (int)MathF.Floor(_baseUnder + Row.LiftAt(u) + Row.VaultAt(u));
    }

    /// <summary>Whether the cell (x, y, z) is solid rock of the arch.</summary>
    internal bool Contains(int x, int y, int z)
    {
        if (y > Top) return false;
        var roof = RoofSpan(x, z, out var under, out var top);
        if (roof && y >= under && y <= top) return true;
        foreach (var pillar in Pillars)
            if (pillar.MayCover(x, z) && pillar.Contains(x, y, z)) return true;
        return roof && y < under && y >= JoinFrom(x, z, under);
    }

    /// <summary>
    /// The lowest cell of the joint between a leg and the roof in column (x, z) under a roof run from
    /// <paramref name="under"/>: where a leg reaches near its full height in the column (its top cell within
    /// <see cref="MegaArchConfig.JoinDepth"/> of its top: a ledge or a lean narrows its edge) but stops at most
    /// <see cref="MegaArchConfig.JoinGap"/> cells short of the underside (lifted toward the rim, or sloping over the
    /// leg), the cells between are rock too, so no sealed pocket opens between a leg and the roof. <paramref name="under"/>
    /// (no joint) where no leg reaches up there.
    /// </summary>
    private int JoinFrom(int x, int z, int under)
    {
        var from = under;
        foreach (var pillar in Pillars)
        {
            if (!pillar.MayCover(x, z)) continue;
            // The leg's highest cell in the column, looked for only near its top
            for (var y = Math.Min(pillar.Top, under - 2); y >= pillar.Top - MegaArchConfig.JoinDepth; y--)
            {
                if (!pillar.Contains(x, y, z)) continue;
                if (under - y - 1 > MegaArchConfig.JoinGap) break;
                from = Math.Min(from, y + 1);
                break;
            }
        }
        return from;
    }

    /// <summary>
    /// The arch's solid cells in column (x, z) as a band mask whose bit k is the cell at <paramref name="bandBase"/> + k
    /// (<see cref="Funky.FunkyColumns"/>' layout), from the cell above the base up.
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        if (x < MinX || x > MaxX || z < MinZ || z > MaxZ) return UInt128.Zero;
        var bits = UInt128.Zero;
        if (RoofSpan(x, z, out var under, out var top))
        {
            for (var y = Math.Max(JoinFrom(x, z, under), bandBase + 1); y <= Math.Min(top, bandBase + 127); y++)
                bits |= UInt128.One << (y - bandBase);
        }
        foreach (var pillar in Pillars)
            if (pillar.MayCover(x, z)) bits |= pillar.Bits(x, z, bandBase);
        return bits;
    }

    /// <summary>
    /// The roof's run of cells in column (x, z), <paramref name="under"/> to <paramref name="top"/> inclusive: false
    /// off the slab or where it thins under <see cref="MegaArchConfig.MinRoofCells"/>.
    /// </summary>
    internal bool RoofSpan(int x, int z, out int under, out int top)
    {
        under = top = 0;
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var u = dx * AxisX + dz * AxisZ;
        if (u < _roofMinU - 1f || u > _roofMaxU + 1f) return false;
        var v = dz * AxisX - dx * AxisZ - Row.LineAt(u);

        // A superellipse footprint: squarish, with rounded corners and ends
        var mid = (_roofMinU + _roofMaxU) * 0.5f;
        var halfLength = (_roofMaxU - _roofMinU) * 0.5f;
        var width = Roof.HalfWidth * (1f + MegaArchConfig.WidthWobble * (2f * Value(u * 0.5f, 0f, 7f, 11) - 1f));
        var a = (u - mid) / halfLength;
        var b = v / width;
        var edge = a * a * a * a + b * b * b * b;
        if (edge >= 1f) return false;

        var lift = Row.LiftAt(u);
        var undersideY = _baseUnder + lift + Row.VaultAt(u) + Roof.RimLift * edge * edge
                         + (Value(x, z, MegaArchConfig.UndersideCell, 12) - 0.5f) * 2f * MegaArchConfig.UndersideJitter;
        var dome = Roof.Dome * (1f - a * a) * (1f - b * b);
        var topY = _roofTop + lift + dome - Roof.RimDrop * edge * edge * edge - Roof.Taper * MathF.Abs(b)
                   + Roof.Bump * MegaArchConfig.TopBump * Value(x, z, MegaArchConfig.TopBumpCell, 13)
                   + MegaArchConfig.TopDetail * Value(x, z, MegaArchConfig.TopDetailCell, 14);
        under = (int)MathF.Floor(undersideY);
        top = (int)MathF.Floor(topY);
        return top - under + 1 >= MegaArchConfig.MinRoofCells;
    }

    // Hashed value noise, 0..1: smooth between the corners of a grid of the given cell size
    private float Value(float x, float z, float cell, int salt)
    {
        var gx = x / cell;
        var gz = z / cell;
        var ix = (int)MathF.Floor(gx);
        var iz = (int)MathF.Floor(gz);
        var fx = MathUtils.SmoothStep(0f, 1f, gx - ix);
        var fz = MathUtils.SmoothStep(0f, 1f, gz - iz);
        var a = Corner(ix, iz, salt);
        var b = Corner(ix + 1, iz, salt);
        var c = Corner(ix, iz + 1, salt);
        var d = Corner(ix + 1, iz + 1, salt);
        return MathUtils.LerpUnclamped(MathUtils.LerpUnclamped(a, b, fx), MathUtils.LerpUnclamped(c, d, fx), fz);
    }

    private float Corner(int ix, int iz, int salt) => SplitMix64.Unit(SplitMix64.Hash(ix, iz, (int)Hash ^ salt), 0);
}
