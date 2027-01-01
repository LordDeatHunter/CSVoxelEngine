using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.LeaningRocks;

/// <summary>
/// Folds the giant leaning rocks (<see cref="LeaningRockSites"/>) into one chunk column inside
/// <see cref="TerrainGenerator.Compute(int, int)"/>, after every pass that cleans the bands, and paints them. The front
/// overhangs, so the cells go into the funky terrain's per-column bands (<see cref="FunkyColumns"/>) over each column's
/// ground; every touched column is sealed (no cave or ore pocket opens in the rock), its height raised to the rock's top
/// and its cover set to <see cref="BandCover.Boulder"/>: plain gray rock with patches of cobble (<see cref="Stamp"/>), the
/// ground under the overhang keeping its grass. No cleanup runs (a rock is whole by itself), so a chunk side never splits
/// one. The identity on every column no rock covers.
/// </summary>
internal static class LeaningRockColumns
{
    private const int Count = Chunk.Size * Chunk.Size;
    private const int CobbleSalt = 0x4C454135; // "LEA5"

    private static readonly ushort Cobble = ContentRegistry.RequireBlock("cobblestone").Id;

    [ThreadStatic] private static List<LeaningRockSite>? t_sites;

    /// <summary>
    /// The chunk column's bands with the rocks folded in: <paramref name="funky"/>'s arrays extended in place or a new set,
    /// or <paramref name="funky"/> unchanged when no rock covers a column here. Raises every covered column's height.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, FunkyColumns? funky)
    {
        if (!LeaningRockSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var sites = t_sites ??= [];
        sites.Clear();
        if (!LeaningRockSites.SitesMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sites))
            return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var cover = funky?.Cover ?? new BandCover[Count];
        var touched = false;
        var lowest = funky?.LowestBase ?? int.MaxValue;
        for (var i = 0; i < Count; i++)
        {
            var banded = solid[i] != UInt128.Zero;
            var ground = banded ? bandBase[i] : heights[i];
            var bits = UInt128.Zero;
            foreach (var site in sites)
                bits |= site.Bits(worldX0 + (i >> Chunk.SizeShift), worldZ0 + (i & Chunk.SizeMask), ground);
            if (bits == UInt128.Zero) continue;
            bandBase[i] = ground;
            solid[i] |= bits | UInt128.One;
            heights[i] = FunkyColumns.TopOf(ground, solid[i]);
            sealedColumns[i] = true;
            cover[i] = BandCover.Boulder;
            lowest = Math.Min(lowest, ground);
            touched = true;
        }
        return touched ? new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover) : funky;
    }

    /// <summary>The finished height of world column (<paramref name="x"/>, <paramref name="z"/>), or the ground a leaning
    /// rock stands on there, so what asks for level land grows right up to the rock.</summary>
    internal static int GroundAt(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return column.Funky is { Cover: { } cover } funky && cover[i] == BandCover.Boulder ? funky.Base[i] : column.Heights[i];
    }

    /// <summary>
    /// Lays the rock of every leaning column of the chunk at world origin (<paramref name="worldX0"/>,
    /// <paramref name="lowerBoundY"/>, <paramref name="worldZ0"/>) over what the ores, the cave palette and the biome
    /// stones made of it: plain stone, and cobble where a coarse lattice field passes a threshold that rises with the
    /// height, so most lies near the foot. The ground cell under the rock keeps its own block.
    /// </summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int lowerBoundY, int worldZ0)
    {
        if (column.Funky is not { Cover: { } cover } funky || column.MaxHeight < lowerBoundY) return;
        for (var i = 0; i < Count; i++)
        {
            if (cover[i] != BandCover.Boulder) continue;
            var x = i >> Chunk.SizeShift;
            var z = i & Chunk.SizeMask;
            var bandBase = funky.Base[i];
            var from = Math.Max(lowerBoundY, bandBase + 1);
            var to = Math.Min(lowerBoundY + Chunk.Size - 1, column.Heights[i]);
            for (var y = from; y <= to; y++)
            {
                if (!FunkyColumns.IsSolid(bandBase, funky.Solid[i], y)) continue;
                var threshold = MathUtils.Lerp(LeaningRockConfig.CobbleFoot, LeaningRockConfig.CobbleHigh,
                    MathF.Min(1f, (y - bandBase) / LeaningRockConfig.CobbleFade));
                blocks[Chunk.Idx(x, y - lowerBoundY, z)] = ValueLattice.Sample(worldX0 + x, y, worldZ0 + z,
                    LeaningRockConfig.CobbleSpacing, CobbleSalt) > threshold ? Cobble : TerrainGenerator.RockBlock;
            }
        }
    }
}
