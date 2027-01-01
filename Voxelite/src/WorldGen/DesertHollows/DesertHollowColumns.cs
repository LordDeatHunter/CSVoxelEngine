using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// Folds the desert hollows (<see cref="DesertHollowSites"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute(int, int)"/>: each column of a hollow becomes a sealed band
/// (<see cref="FunkyColumns"/>) of its rock, so no cave opens in its walls or floors, its height the band's top, so the sun
/// lights the basin and the clefts' slits, and no cave mouth opens on it. The identity off every hollow.
/// </summary>
internal static class DesertHollowColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<DesertHollow>? t_hollows;

    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, float[] entrance, FunkyColumns? funky)
    {
        if (!DesertHollowSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var hollows = t_hollows ??= [];
        hollows.Clear();
        if (!DesertHollowSites.Gather(worldX0, worldZ0, worldX0 + Chunk.SizeMask, worldZ0 + Chunk.SizeMask, hollows)) return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var cover = funky?.Cover ?? new BandCover[Count];
        var lowest = funky?.LowestBase ?? int.MaxValue;
        var touched = false;
        for (var i = 0; i < Count; i++)
            foreach (var hollow in hollows)
            {
                if (!hollow.TryColumn(worldX0 + (i >> Chunk.SizeShift), worldZ0 + (i & Chunk.SizeMask), heights[i],
                        out var rock, out var wears)) continue;
                (bandBase[i], solid[i], sealedColumns[i], cover[i]) = (hollow.BandBase, rock, true, wears);
                heights[i] = FunkyColumns.TopOf(hollow.BandBase, rock);
                entrance[i] = 0f;
                lowest = Math.Min(lowest, hollow.BandBase);
                touched = true;
                break;
            }
        return touched ? new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover, funky?.Ground) : funky;
    }
}
