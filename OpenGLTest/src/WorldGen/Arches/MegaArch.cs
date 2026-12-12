using System;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// One mega arch: a thick, rugged roof slab held up by a row of pillars along a horizontal axis, with open arches
/// between them (<see cref="MegaArchSites"/> decides where one stands). The pillars are <see cref="SweptForm"/>s (the
/// spires' shape code: wider at the foot, stepped and lobed faces) standing on their own floor and reaching
/// <see cref="MegaArchConfig.PillarOverlap"/> into the roof; one end pillar may run on past the roof's top into a spire
/// leg. The roof is one cell run per column, between an underside that arches up to <see cref="CrownY"/> midway
/// between two pillars and dips toward each pillar, and a top that domes over the middle and wears a blocky,
/// stepped noise; toward its rounded rim the top drops and the underside lifts, so the slab's edge is rounded.
/// A pure value: every cell is a function of the fields and <see cref="Hash"/>, so any chunk evaluates it the same.
/// </summary>
internal sealed class MegaArch
{
    /// <summary>The arch's center and its unit axis (the row of pillars runs along it).</summary>
    internal readonly float CenterX, CenterZ, AxisX, AxisZ;

    /// <summary>The size roll, 0 (the smallest) to 1 (the largest).</summary>
    internal readonly float Size;

    /// <summary>Whether it stands in water (a sea or a lake) rather than on land.</summary>
    internal readonly bool Wet;

    /// <summary>The water's level, or on land the highest ground under the roof: the arches' clearance is measured from it.</summary>
    internal readonly int FloorY;

    /// <summary>The underside's height at the middle of each arch.</summary>
    internal readonly int CrownY;

    internal readonly SweptForm[] Pillars;

    /// <summary>Each pillar's position along the axis, ascending, and how far along the axis the roof's underside stays
    /// down over it (the arch springs from there to the next pillar's).</summary>
    private readonly float[] _pillarU, _pillarHalf;

    private readonly float _roofMinU, _roofMaxU, _halfWidth, _baseUnder, _roofTop, _dome;
    internal readonly ulong Hash;

    /// <summary>The inclusive world box of every column a cell can stand in.</summary>
    internal readonly int MinX, MinZ, MaxX, MaxZ;

    /// <summary>The highest cell any column can hold.</summary>
    internal readonly int Top;

    internal MegaArch(float centerX, float centerZ, float axisX, float axisZ, float size, bool wet, int floorY,
        int crownY, SweptForm[] pillars, float[] pillarU, float[] pillarHalf, float roofMinU, float roofMaxU, float halfWidth, float thickness,
        float dome, ulong hash)
    {
        (CenterX, CenterZ, AxisX, AxisZ, Size, Wet, FloorY, CrownY) =
            (centerX, centerZ, axisX, axisZ, size, wet, floorY, crownY);
        Pillars = pillars;
        _pillarU = pillarU;
        _pillarHalf = pillarHalf;
        (_roofMinU, _roofMaxU, _halfWidth, _dome, Hash) = (roofMinU, roofMaxU, halfWidth, dome, hash);
        _baseUnder = crownY - (crownY - floorY) * MegaArchConfig.CrownRiseShare;
        _roofTop = crownY + thickness;
        Top = (int)MathF.Ceiling(_roofTop + dome + MegaArchConfig.TopBump + MegaArchConfig.TopDetail) + 1;

        // The roof's box: its corners along the axis and across it at the widest wobble
        var halfLength = MathF.Max(MathF.Abs(roofMinU), MathF.Abs(roofMaxU));
        var across = halfWidth * (1f + MegaArchConfig.WidthWobble) + 1f;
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

    /// <summary>The arches' midpoints along the axis (between each pair of neighboring pillars), in world space.</summary>
    internal (float X, float Z) ArchMid(int arch)
    {
        var u = (_pillarU[arch] + _pillarU[arch + 1]) * 0.5f;
        return (CenterX + AxisX * u, CenterZ + AxisZ * u);
    }

    /// <summary>How many arches (spans between two pillars) the row has.</summary>
    internal int Arches => _pillarU.Length - 1;

    /// <summary>Whether the cell (x, y, z) is solid rock of the arch.</summary>
    internal bool Contains(int x, int y, int z)
    {
        if (y > Top) return false;
        if (RoofSpan(x, z, out var under, out var top) && y >= under && y <= top) return true;
        foreach (var pillar in Pillars)
            if (pillar.MayCover(x, z) && pillar.Contains(x, y, z)) return true;
        return false;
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
            for (var y = Math.Max(under, bandBase + 1); y <= Math.Min(top, bandBase + 127); y++)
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
        var v = dz * AxisX - dx * AxisZ;
        if (u < _roofMinU - 1f || u > _roofMaxU + 1f) return false;

        // A superellipse footprint: squarish, with rounded corners and ends
        var mid = (_roofMinU + _roofMaxU) * 0.5f;
        var halfLength = (_roofMaxU - _roofMinU) * 0.5f;
        var width = _halfWidth * (1f + MegaArchConfig.WidthWobble * (2f * Value(u * 0.5f, 0f, 7f, 11) - 1f));
        var a = (u - mid) / halfLength;
        var b = v / width;
        var edge = a * a * a * a + b * b * b * b;
        if (edge >= 1f) return false;

        var undersideY = Underside(u) + MegaArchConfig.RimLift * edge * edge
                         + (Value(x, z, MegaArchConfig.UndersideCell, 12) - 0.5f) * 2f * MegaArchConfig.UndersideJitter;
        var dome = _dome * (1f - a * a) * (1f - b * b);
        var topY = _roofTop + dome - MegaArchConfig.RimDrop * edge * edge * edge
                   + MegaArchConfig.TopBump * Value(x, z, MegaArchConfig.TopBumpCell, 13)
                   + MegaArchConfig.TopDetail * Value(x, z, MegaArchConfig.TopDetailCell, 14);
        under = (int)MathF.Floor(undersideY);
        top = (int)MathF.Floor(topY);
        return top - under + 1 >= MegaArchConfig.MinRoofCells;
    }

    // The underside along the axis: down at the base over each pillar's width (where the pillar reaches into the roof)
    // and past the end pillars, and up to the crown in a rounded arch between two pillars' faces
    private float Underside(float u)
    {
        var last = _pillarU.Length - 1;
        if (u <= _pillarU[0] || u >= _pillarU[last]) return _baseUnder;
        var k = 0;
        while (u > _pillarU[k + 1]) k++;
        var from = _pillarU[k] + _pillarHalf[k];
        var to = _pillarU[k + 1] - _pillarHalf[k + 1];
        if (u <= from || u >= to) return _baseUnder;
        var t = (u - from) / (to - from);
        var arch = MathF.Pow(MathF.Sin(MathF.PI * t), 0.6f);
        return _baseUnder + (CrownY - _baseUnder) * arch;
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
