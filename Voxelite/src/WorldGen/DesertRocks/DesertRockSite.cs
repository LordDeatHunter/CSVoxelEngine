using System;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.DesertRocks;

/// <summary>
/// One accepted desert rock formation (<see cref="DesertRockSites"/>): its kind and center, the solid forms it folds into
/// the funky bands (layered rock bodies, arch ribs, hoodoo spires, wave swells) less the hollows eroded into them (rock
/// bores: alcoves, tunnels, grottoes), the paint its rock wears (<see cref="Cover"/>) and the inclusive world box holding
/// all of it. A pure value built once per cell.
/// </summary>
internal sealed class DesertRockSite
{
    internal readonly DesertRockKind Kind;
    internal readonly float CenterX, CenterZ;
    internal readonly LayeredRock[] Bodies;
    internal readonly ArchRib[] Ribs;
    internal readonly SweptForm[] Spires;
    internal readonly WaveSwell? Swell;
    internal readonly RockBore[] Hollows;

    /// <summary>The paint of the formation's rock: layered strata, or the wave rock's swirled bands.</summary>
    internal readonly BandCover Cover;

    /// <summary>The inclusive world box (x and z) of every form of the site.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box;

    /// <summary>The highest solid cell any column can hold.</summary>
    internal readonly int Top;

    internal DesertRockSite(DesertRockKind kind, float centerX, float centerZ, LayeredRock[]? bodies = null,
        ArchRib[]? ribs = null, SweptForm[]? spires = null, WaveSwell? swell = null, RockBore[]? hollows = null)
    {
        Kind = kind;
        CenterX = centerX;
        CenterZ = centerZ;
        Bodies = bodies ?? [];
        Ribs = ribs ?? [];
        Spires = spires ?? [];
        Swell = swell;
        Hollows = hollows ?? [];
        Cover = kind == DesertRockKind.WaveRock ? BandCover.Swirled : BandCover.Layered;
        (Box, Top) = Extent();
    }

    /// <summary>Whether the site's box meets the inclusive box [minX, maxX] x [minZ, maxZ].</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        Box.MaxX >= minX && Box.MinX <= maxX && Box.MaxZ >= minZ && Box.MinZ <= maxZ;

    /// <summary>Whether the cell (x, y, z) is the formation's rock (in a form and in no hollow).</summary>
    internal bool Contains(int x, int y, int z)
    {
        foreach (var hollow in Hollows)
            if (In(hollow, x, y, z)) return false;
        foreach (var body in Bodies)
            if (In(body, x, y, z)) return true;
        foreach (var rib in Ribs)
            if (In(rib, x, y, z)) return true;
        foreach (var spire in Spires)
            if (In(spire, x, y, z)) return true;
        if (Swell is not { } swell) return false;
        var s = swell.SurfaceAt(x, z);
        return s >= 1f && y <= swell.BaseY + (int)MathF.Floor(s);
    }

    /// <summary>
    /// The formation's rock in column (x, z) as a band mask over <paramref name="bandBase"/>
    /// (<see cref="FunkyColumns"/>' layout): every form's cells less every hollow's.
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        if (x < Box.MinX || x > Box.MaxX || z < Box.MinZ || z > Box.MaxZ) return UInt128.Zero;
        var bits = UInt128.Zero;
        foreach (var body in Bodies) bits |= ColumnBits(body, x, z, bandBase);
        foreach (var rib in Ribs) bits |= ColumnBits(rib, x, z, bandBase);
        foreach (var spire in Spires) bits |= ColumnBits(spire, x, z, bandBase);
        if (Swell is { } swell) bits |= swell.Bits(x, z, bandBase);
        if (bits == UInt128.Zero) return bits;
        foreach (var hollow in Hollows) bits &= ~ColumnBits(hollow, x, z, bandBase);
        return bits;
    }

    private static bool In<T>(in T shape, int x, int y, int z) where T : struct, ISolidShape
    {
        var b = shape.Bounds;
        return x >= b.MinX && x <= b.MaxX && z >= b.MinZ && z <= b.MaxZ && y >= b.MinY && y <= b.MaxY
               && shape.Contains(x, y, z);
    }

    private static UInt128 ColumnBits<T>(in T shape, int x, int z, int bandBase) where T : struct, ISolidShape
    {
        var b = shape.Bounds;
        if (x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) return UInt128.Zero;
        return BandShapes.Bits(shape, x, z, bandBase, b.MinY, b.MaxY);
    }

    private ((int, int, int, int) Box, int Top) Extent()
    {
        var (minX, minZ, maxX, maxZ) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        var top = int.MinValue;
        foreach (var body in Bodies) Grow(body.Bounds);
        foreach (var rib in Ribs) Grow(rib.Bounds);
        foreach (var spire in Spires) Grow(spire.Bounds);
        if (Swell is { } swell)
            Grow((swell.Box.MinX, swell.BaseY, swell.Box.MinZ, swell.Box.MaxX, swell.Top, swell.Box.MaxZ));
        return ((minX, minZ, maxX, maxZ), top);

        void Grow((int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) b)
        {
            minX = Math.Min(minX, b.MinX);
            minZ = Math.Min(minZ, b.MinZ);
            maxX = Math.Max(maxX, b.MaxX);
            maxZ = Math.Max(maxZ, b.MaxZ);
            top = Math.Max(top, b.MaxY);
        }
    }
}
