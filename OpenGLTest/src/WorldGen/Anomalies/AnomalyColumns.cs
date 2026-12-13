using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// Folds the anomalies (<see cref="AnomalySites"/>) into one chunk column inside <see cref="TerrainGenerator.Compute"/>.
/// <see cref="Gather"/> collects the few sites whose box meets the chunk column once; <see cref="Cut"/> then lowers each
/// column a sinkhole or a slot canyon reaches (bare walls inside, the slumped mouth keeps its soil); and
/// <see cref="Apply"/>, after the mega arches, ORs the forms' cells into the funky terrain's bands
/// (<see cref="FunkyColumns"/>) the way the scorchlands fold theirs: each touched column's band starts at its ground (or
/// the funky band it already has), <see cref="FunkyCleanup"/> drops stray flecks and fills dark pockets (the lit air
/// under an island and inside a hollow hill stays open: <see cref="AnomalyConfig.OpenAirDepth"/>), every touched column
/// is sealed (no cave or ore pocket opens in a form) and wears the site's cover (<see cref="BandCover"/>: earth for most,
/// bare rock for needles and desert forms), and its height is raised to its band's top. The fill, the cliff strata, trees,
/// skylight, the map and the far LOD all see the forms with no hook of their own. The identity on every chunk column no
/// site reaches, and on every column of a Legacy world.
/// </summary>
internal static class AnomalyColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    /// <summary>
    /// The sites whose box meets chunk column (<paramref name="chunkX"/>, <paramref name="chunkZ"/>), in a fresh list,
    /// or null when none does.
    /// </summary>
    internal static List<AnomalySite>? Gather(int chunkX, int chunkZ)
    {
        if (!AnomalySites.Active) return null;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var sites = new List<AnomalySite>(2);
        return AnomalySites.SitesMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sites)
            ? sites : null;
    }

    /// <summary>
    /// Lowers column (<paramref name="x"/>, <paramref name="z"/>)'s <paramref name="height"/> by every gathered site's
    /// cuts. Returns 2 inside a shaft or a slot (its walls are bare), 1 on a slumped mouth, 0 where no cut reaches.
    /// </summary>
    internal static int Cut(List<AnomalySite> sites, float x, float z, ref int height)
    {
        var hit = 0;
        var ix = (int)x;
        var iz = (int)z;
        foreach (var site in sites)
            if (site.Meets(ix, iz, ix, iz)) hit = Math.Max(hit, site.Cut(x, z, ref height));
        return hit;
    }

    /// <summary>
    /// The chunk column's bands with the gathered sites' forms folded in: <paramref name="funky"/> itself (its arrays
    /// extended in place) or a new set, or <paramref name="funky"/> unchanged when no form reaches the chunk column.
    /// Raises the height of every column the forms touch to its band's top.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, List<AnomalySite>? sites, int[] heights,
        FunkyColumns? funky)
    {
        if (sites is null) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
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
            var bare = false;
            foreach (var site in sites)
            {
                if (!site.HasForms || !site.Meets(x, z, x, z)) continue;
                var siteBits = site.Bits(x, z, b);
                if (siteBits == UInt128.Zero) continue;
                bits |= siteBits;
                bare |= site.Bare;
            }
            if (bits == UInt128.Zero) continue;
            if (!banded) bandBase[i] = b;
            // A pinhole where a skirt's ledges step out over its foot is filled, so no one-cell pocket is sealed
            bits |= solid[i] | UInt128.One;
            solid[i] = bits | (~bits & (bits << 1) & (bits >> 1));
            sealedColumns[i] = true;
            cover[i] = bare ? BandCover.Bare : BandCover.Earthen;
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
        FunkyCleanup.Clean(heights, bandBase, solid, lowest, highest, AnomalyConfig.OpenAirDepth);

        for (var i = 0; i < Count; i++)
        {
            if (solid[i] == UInt128.Zero) continue;
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
        }
        return new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover);
    }
}
