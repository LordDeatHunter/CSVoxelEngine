using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Monoliths;

/// <summary>
/// Folds the rock monoliths (<see cref="MonolithSites"/>) into one chunk column inside
/// <see cref="TerrainGenerator.Compute"/>, after the spires and mega arches. A monolith bulges and leans, so its cells
/// go into the funky terrain's per-column bands (<see cref="FunkyColumns"/>): each covered column's band starts at its
/// ground (or keeps the band it already has) and gains the monoliths' cells, OR-ed in, with a one-cell pinhole filled.
/// Every touched column is sealed (<see cref="FunkyColumns.Sealed"/>, so no cave or ore pocket opens in the rock) and
/// its height is raised to its band's top. No cleanup runs: the shape is whole (its body and boulders run straight down to the ground), so a chunk
/// side never splits it and neighbors meet without a seam. The fill (the biome's cover on every exposed top straight on
/// the stone, so the crown and the ledges are green and the faces bare), the cliff strata, trees, skylight, the map and
/// the far LOD all see the monoliths with no hook of their own. The identity on every chunk column no group reaches.
/// </summary>
internal static class MonolithColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<MonolithGroup>? _groups;

    /// <summary>
    /// The chunk column's bands with the monoliths folded in: <paramref name="funky"/> itself (its arrays extended in
    /// place) or a new set, or <paramref name="funky"/> unchanged when no monolith reaches the chunk column. Raises the
    /// height of every column a monolith touches to its band's top.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, FunkyColumns? funky)
    {
        if (!MonolithSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var groups = _groups ??= new List<MonolithGroup>();
        groups.Clear();
        if (!MonolithSites.GroupsMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, groups))
            return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var touched = false;
        for (var i = 0; i < Count; i++)
        {
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            var banded = solid[i] != UInt128.Zero;
            var b = banded ? bandBase[i] : heights[i];
            var bits = UInt128.Zero;
            foreach (var group in groups)
                if (group.Meets(x, z, x, z)) bits |= group.Bits(x, z, b);
            if (bits == UInt128.Zero) continue;
            if (!banded) bandBase[i] = b;
            // A one-cell pinhole where a bed or a boulder steps out over the face fills, so no pocket is sealed
            bits |= solid[i] | UInt128.One;
            solid[i] = bits | (~bits & (bits << 1) & (bits >> 1));
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
            sealedColumns[i] = true;
            touched = true;
        }
        if (!touched) return funky;

        var lowest = funky?.LowestBase ?? int.MaxValue;
        for (var i = 0; i < Count; i++)
            if (solid[i] != UInt128.Zero) lowest = Math.Min(lowest, bandBase[i]);
        return new FunkyColumns(bandBase, solid, lowest, sealedColumns, funky?.Cover);
    }
}
