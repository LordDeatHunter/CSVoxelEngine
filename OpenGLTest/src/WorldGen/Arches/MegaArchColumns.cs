using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// Folds the mega arches (<see cref="MegaArchSites"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute"/>, after the spires. Like a spire, an arch is not a heightmap shape (its roof
/// spans open air or water), so its cells go into the funky terrain's per-column bands (<see cref="FunkyColumns"/>):
/// each covered column's band starts at its ground, or its sea or lake floor (or keeps the band it already has), and
/// gains the arch's cells, OR-ed in, and its height is raised to the band's top. Water stays: a wet column keeps its
/// bed and level, so the fill floods every band cell the arch leaves open up to the level (the arches open at the
/// waterline). Every column it touches is sealed (<see cref="FunkyColumns.Sealed"/>): the carvers and underground
/// stamps measure their depth from its ground, not from the roof, so no cave riddles a pillar. No cleanup runs: the
/// shape is built whole (pillars standing on the floor, one roof run per column, no pocket), so a chunk side never
/// cuts it and neighbors meet without a seam. The fill
/// (<see cref="FunkyTerrain.FillColumn"/>: a soil cap on exposed tops, stone faces and undersides, stone under the
/// water), the far LOD, skylight and the map see the arch with no hook of their own. The identity on every chunk column
/// no arch reaches.
/// </summary>
internal static class MegaArchColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<MegaArch>? _arches;

    /// <summary>
    /// The chunk column's bands with the arches folded in: <paramref name="funky"/> itself (its arrays extended in
    /// place) or a new set, or <paramref name="funky"/> unchanged when no arch reaches the chunk column. Raises the
    /// height of every column an arch touches to its band's top.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, FunkyColumns? funky)
    {
        if (!MegaArchSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var arches = _arches ??= new List<MegaArch>();
        arches.Clear();
        if (!MegaArchSites.ArchesMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, arches))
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
            foreach (var arch in arches) bits |= arch.Bits(x, z, b);
            if (bits == UInt128.Zero) continue;
            if (!banded) bandBase[i] = b;
            solid[i] |= bits | UInt128.One;
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
            sealedColumns[i] = true;
            touched = true;
        }
        if (!touched) return funky;

        var lowest = funky?.LowestBase ?? int.MaxValue;
        for (var i = 0; i < Count; i++)
            if (solid[i] != UInt128.Zero) lowest = Math.Min(lowest, bandBase[i]);
        return new FunkyColumns(bandBase, solid, lowest, sealedColumns);
    }
}
