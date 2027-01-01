using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.DesertRocks;

/// <summary>
/// Folds the desert rock formations (<see cref="DesertRockSites"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute"/>, after the anomalies. Like a mega arch, a formation is not a heightmap shape
/// (an arch spans open air, a cave rock is hollow), so its cells go into the funky terrain's per-column bands
/// (<see cref="FunkyColumns"/>): each covered column's band starts at its ground (or keeps the band it already has) and
/// gains the formation's cells, OR-ed in (a one- or two-cell fleck over air dropped and a one-cell pinhole filled,
/// <see cref="FunkyTerrain.Tidy"/>), and its height is raised to the
/// band's top. Every touched column is sealed (no cave, lava or ore pocket opens in the rock) and wears the formation's
/// paint (<see cref="BandCover.Layered"/> or <see cref="BandCover.Swirled"/>, read by <see cref="DesertRockStrata"/>).
/// <see cref="FunkyCleanup"/> then drops any crumb and fills any sealed pocket (two forms meeting can wall one in) with
/// <see cref="DesertRockConfig.OpenAirDepth"/>, deep enough that every hollow stays open; it never decides across a
/// chunk side, so neighbors meet without a seam. The fill, skylight, the map and the far LOD see the rock with no hook of their own. The identity
/// on every chunk column no formation reaches, and on every column of a Legacy world.
/// </summary>
internal static class DesertRockColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<DesertRockSite>? _sites;

    /// <summary>
    /// The chunk column's bands with the formations folded in: <paramref name="funky"/> itself (its arrays extended in
    /// place) or a new set, or <paramref name="funky"/> unchanged when no formation reaches the chunk column. Raises the
    /// height of every column a formation touches to its band's top.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, FunkyColumns? funky)
    {
        if (!DesertRockSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var sites = _sites ??= new List<DesertRockSite>();
        sites.Clear();
        if (!DesertRockSites.SitesMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sites))
            return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var cover = funky?.Cover ?? new BandCover[Count];
        var touched = false;
        for (var i = 0; i < Count; i++)
        {
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            var banded = solid[i] != UInt128.Zero;
            var b = banded ? bandBase[i] : heights[i];
            var bits = UInt128.Zero;
            var paint = BandCover.Layered;
            foreach (var site in sites)
            {
                var siteBits = site.Bits(x, z, b);
                if (siteBits == UInt128.Zero) continue;
                bits |= siteBits;
                paint = site.Cover;
            }
            if (bits == UInt128.Zero) continue;
            if (!banded) bandBase[i] = b;
            // A lone fleck the lumps or a hollow's edge left over air drops and a one-cell pinhole fills
            solid[i] |= FunkyTerrain.Tidy(bits | UInt128.One);
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
            sealedColumns[i] = true;
            cover[i] = paint;
            touched = true;
        }
        if (!touched) return funky;

        var lowest = int.MaxValue;
        var highest = int.MinValue;
        for (var i = 0; i < Count; i++)
        {
            if (solid[i] == UInt128.Zero) continue;
            lowest = Math.Min(lowest, bandBase[i]);
            highest = Math.Max(highest, FunkyColumns.TopOf(bandBase[i], solid[i]));
        }
        // A sealed pocket left between two forms (a leg and its plinth) fills, as does any crumb the lumps cut off; the
        // hollows stay open, all of them within OpenAirDepth of the sky
        FunkyCleanup.Clean(heights, bandBase, solid, lowest, highest, DesertRockConfig.OpenAirDepth);
        for (var i = 0; i < Count; i++)
            if (solid[i] != UInt128.Zero) heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
        return new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover);
    }
}
