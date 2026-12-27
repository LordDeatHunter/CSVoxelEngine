using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The hollows under a craggy range's ledges (<see cref="CraggyRanges"/>): deep recesses cut into the wall below a path,
/// side by side between thick rock ribs, each arched, its roof the ledge's lip. A hollow is a pure test of a cell's depth
/// into the smooth flank, so two chunks agree on it without reading each other. In front of the roofed columns the ground
/// is the hollow's own floor, which <see cref="Shape"/> already gives the height term; under the roof <see cref="Apply"/>
/// takes the cells out of the columns' bands. It only removes rock under a roof of at least
/// <see cref="CraggyRangeConfig.HollowMinRoof"/> cells that joins the flank behind it, so nothing it leaves floats.
/// </summary>
internal static class CraggyHollows
{
    private const int Count = Chunk.Size * Chunk.Size;

    /// <summary>One hollow at one column, in blocks of rise over the base: its floor and roof there, how deep it cuts at its
    /// widest, and how far under the ledge's level the flank still carries the roof.</summary>
    private readonly record struct Hollow(float Floor, float Roof, float Depth, float RoofedFrom);

    // The hollow under ledge k at the column, or false between two hollows, at a ledge's end and where another ledge runs
    // too close under this one
    private static bool TryHollow(CraggyRangeSite site, in CraggySpot spot, in CraggyRanges.Flank flank, int k,
        in CraggyRanges.Path path, out Hollow hollow)
    {
        hollow = default;
        if (path.Width < site.Ledges[k].Width * 0.95f || flank.Slope < CraggyRangeConfig.HollowMinSlope) return false;
        // Stretches of uneven length along the face, a rib between each two
        var at = spot.Contour / CraggyRangeConfig.HollowPeriod + 0.37f * k;
        var i = (int)MathF.Floor(at);
        var start = i + Edge(site, spot.Side, k, i);
        if (at < start)
        {
            i--;
            start = i + Edge(site, spot.Side, k, i);
        }
        else if (at >= i + 1 + Edge(site, spot.Side, k, i + 1))
        {
            i++;
            start = i + Edge(site, spot.Side, k, i);
        }
        var h = Hash(site, spot.Side, k, i);
        if (SplitMix64.Unit(h, 1) >= CraggyRangeConfig.HollowChance) return false;
        var end = i + 1 + Edge(site, spot.Side, k, i + 1);
        var across = MathF.Abs(2f * (at - start) / (end - start) - 1f);
        // Wide open in the middle, closing fast at the ribs
        var open = 1f - MathF.Pow(across * 1.08f, 3.5f);
        if (open <= 0.05f) return false;

        var roof = path.Level - MathUtils.Lerp(CraggyRangeConfig.HollowMinRoof, CraggyRangeConfig.HollowMaxRoof,
            SplitMix64.Unit(h, 2)) - CraggyRangeConfig.HollowArchDrop * (1f - open);
        var floor = path.Level - MathUtils.Lerp(CraggyRangeConfig.HollowMinHeight, CraggyRangeConfig.HollowMaxHeight,
            SplitMix64.Unit(h, 3));
        // Never through a path below, and never into the foot
        for (var j = 0; j < site.Ledges.Length; j++)
        {
            var other = site.Ledges[j].RiseAt(spot.Along) + flank.Wander;
            if (j == k) continue;
            if (other >= path.Level && other < path.Level + CraggyRangeConfig.HollowLeastHeight) return false;
            if (other < path.Level) floor = MathF.Max(floor, other);
        }
        floor = MathF.Max(floor, CraggyRangeConfig.FootFadeRise);
        if (roof - floor < CraggyRangeConfig.HollowLeastHeight) return false;
        var depth = open * MathUtils.Lerp(CraggyRangeConfig.HollowMinDepth, CraggyRangeConfig.HollowMaxDepth,
            SplitMix64.Unit(h, 4));
        hollow = new Hollow(floor, roof, depth, path.Level - path.Under);
        return true;
    }

    private static ulong Hash(CraggyRangeSite site, int side, int k, int i) =>
        SplitMix64.Hash(i, 2 * k + (side > 0 ? 1 : 0), (int)site.Hash);

    // Where the rib before hollow i stands, moved off its even place
    private static float Edge(CraggyRangeSite site, int side, int k, int i) =>
        0.6f * (SplitMix64.Unit(Hash(site, side, k, i), 0) - 0.5f);

    // Whether the cell whose middle stands at the given rise is hollowed out: nearer the face than the hollow is deep there,
    // the back curving in from the floor to its deepest and out again to the roof
    private static bool IsOpen(in Hollow hollow, in CraggyRanges.Flank flank, float at)
    {
        if (at <= hollow.Floor || at >= hollow.Roof) return false;
        var v = (at - hollow.Floor) / (hollow.Roof - hollow.Floor);
        var inset = (flank.Rise - at) / MathF.Min(flank.Slope, 3.2f);
        return inset < hollow.Depth * MathF.Sqrt(4f * v * (1f - v));
    }

    /// <summary>
    /// The hollows' share of the height term at a column whose surface has come to <paramref name="rise"/>: in front of a
    /// hollow's roof the surface drops to the hollow's floor (the ledge's lip ends in the air); under a roof it keeps its
    /// height. Returns whether a hollow is cut under the column's surface.
    /// </summary>
    internal static bool Shape(CraggyRangeSite site, in CraggySpot spot, in CraggyRanges.Flank flank, float baseHeight,
        ref float rise, ref float flat)
    {
        // Dropping to one hollow's floor can take the roof off another, so the exposed ones are cut until none is left
        for (var again = true; again;)
        {
            again = false;
            for (var k = 0; k < site.Ledges.Length; k++)
            {
                var path = PathUnder(site, spot, flank, k);
                if (path.Width <= 0f || !TryHollow(site, spot, flank, k, path, out var hollow)
                    || rise <= hollow.Floor || IsRoofed(hollow, flank, baseHeight, Row(baseHeight + rise))) continue;
                var y = Row(baseHeight + MathF.Min(rise, flank.Rise));
                while (IsOpen(hollow, flank, y - baseHeight)) y--;
                if (y + 0.01f - baseHeight >= rise) continue;
                rise = y + 0.01f - baseHeight;
                flat = 0f;
                again = true;
            }
        }
        for (var k = 0; k < site.Ledges.Length; k++)
        {
            var path = PathUnder(site, spot, flank, k);
            if (path.Width > 0f && TryHollow(site, spot, flank, k, path, out var hollow)
                && IsRoofed(hollow, flank, baseHeight, Row(baseHeight + rise)) && IsAnyOpen(hollow, flank, baseHeight))
                return true;
        }
        return false;
    }

    private static int Row(float height) => (int)MathF.Floor(height);

    // Whether the column of the given height still carries the hollow's roof: back from the lip, with the roof's least
    // thickness over the opening (another path may have cut the column lower, and a thinner crust would hang loose)
    private static bool IsRoofed(in Hollow hollow, in CraggyRanges.Flank flank, float baseHeight, int height) =>
        flank.Rise >= hollow.RoofedFrom
        && height - Row(baseHeight + hollow.Roof) >= (int)CraggyRangeConfig.HollowMinRoof;

    private static bool IsAnyOpen(in Hollow hollow, in CraggyRanges.Flank flank, float baseHeight)
    {
        for (var y = Row(baseHeight + hollow.Roof); y - baseHeight > hollow.Floor; y--)
            if (IsOpen(hollow, flank, y - baseHeight)) return true;
        return false;
    }

    // The ledge as it runs at the column whatever the flank's height there, since a hollow reaches far under and behind it
    private static CraggyRanges.Path PathUnder(CraggyRangeSite site, in CraggySpot spot, in CraggyRanges.Flank flank, int k)
    {
        var level = site.Ledges[k].RiseAt(spot.Along) + flank.Wander;
        var slope = MathF.Min(flank.Slope, 3.2f);
        // Out of the hollow's reach, up the flank or down it
        if (flank.Rise > level + CraggyRangeConfig.HollowMaxDepth * slope
            || flank.Rise < level - CraggyRangeConfig.HollowMaxHeight) return default;
        return CraggyRanges.PathAt(site, spot, flank, k, level);
    }

    internal static UInt128 CellsOf(CraggyRangeSite site, in CraggySpot spot, in CraggyRanges.Flank flank, float baseHeight,
        int height, out int bandBase)
    {
        bandBase = height;
        var open = UInt128.Zero;
        // The band's top row is the column's: its cells are collected downward from there, then turned over
        Span<int> rows = stackalloc int[2 * CraggyRangeConfig.MaxLedges * 40];
        var count = 0;
        for (var k = 0; k < site.Ledges.Length; k++)
        {
            var path = PathUnder(site, spot, flank, k);
            if (path.Width <= 0f || !TryHollow(site, spot, flank, k, path, out var hollow)
                || !IsRoofed(hollow, flank, baseHeight, height)) continue;
            for (var y = Row(baseHeight + hollow.Roof); y - baseHeight > hollow.Floor && y > height - 120; y--)
            {
                if (!IsOpen(hollow, flank, y - baseHeight)) continue;
                rows[count++] = y;
                bandBase = Math.Min(bandBase, y - 1);
            }
        }
        for (var i = 0; i < count; i++) open |= UInt128.One << (rows[i] - bandBase);
        return open;
    }

    // The cells to open under a column's top: the room over a roofed trail, or its range's hollows
    private static UInt128 OpenCells(in CraggyColumn range, int x, int z, int height, out int foot)
    {
        foot = range.TrailRow;
        if (range.RoofedTo > 0) return ((UInt128.One << (range.RoofedTo - foot)) - UInt128.One) << 1;
        return range.OwnCeiling > 0f ? TrailRanges.HollowCells(x, z, range.Gate, height, out foot)
            : CraggyRanges.HollowCells(x, z, range.Gate, height, out foot);
    }

    /// <summary>
    /// Takes the hollows out of one chunk column's bands (<see cref="FunkyColumns"/>), given the range column at each cell
    /// (<paramref name="craggy"/>, null when none is hollowed): <paramref name="funky"/> itself, its arrays extended in
    /// place, or a new set. Heights are untouched: the height term already gave each column its real top. A column another
    /// form has raised or cut keeps its rock whole.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, CraggyColumn[]? craggy, int[] heights, FunkyColumns? funky)
    {
        if (craggy is null) return funky;
        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var cover = funky?.Cover ?? new BandCover[Count];
        var lowest = funky?.LowestBase ?? int.MaxValue;
        var touched = false;
        for (var i = 0; i < Count; i++)
        {
            if (!craggy[i].Hollow || solid[i] != UInt128.Zero || heights[i] != (int)craggy[i].Target) continue;
            var x = chunkX * Chunk.Size + (i >> Chunk.SizeShift);
            var z = chunkZ * Chunk.Size + (i & Chunk.SizeMask);
            var open = OpenCells(craggy[i], x, z, heights[i], out var foot);
            if (open == UInt128.Zero) continue;
            var rows = heights[i] - foot + 1;
            bandBase[i] = foot;
            solid[i] = ((UInt128.One << rows) - UInt128.One) & ~open;
            sealedColumns[i] = true;
            cover[i] = BandCover.CapOnly;
            lowest = Math.Min(lowest, foot);
            touched = true;
        }
        return touched ? new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover) : funky;
    }
}
