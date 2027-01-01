using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Prows;

/// <summary>
/// Folds the cliff prows (<see cref="CliffProwSites"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute(int, int)"/>, after the craggy ranges' hollows: each covered column gains the prow's
/// run of rock in its band (<see cref="FunkyColumns"/>), over the ground or the hollow already there, is sealed (no cave
/// opens in it) and raised to the prow's top. It counts as the land the prow grows from (<see cref="CliffProwShape.Land"/>), whose cover
/// (<see cref="BandCover.Turf"/>), rock and snow it wears, while the ground under it keeps its own
/// (<see cref="FunkyColumns.Ground"/>). A ledge path keeps
/// its headroom where the rock comes down over it, and water keeps its bed, its level and the air over it. No cleanup runs:
/// a prow is whole, so a chunk side never splits it. The identity on every chunk column no prow reaches.
/// </summary>
internal static class CliffProwColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<CliffProw>? t_prows;

    internal static FunkyColumns? Apply(int chunkX, int chunkZ, RangeColumns ranges, int[] heights, int[] bed,
        int[] waterLevel, Biome[] biomes, FunkyColumns? funky)
    {
        if (!CliffProwSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var prows = t_prows ??= [];
        prows.Clear();
        if (!CliffProwSites.Gather(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, prows)) return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var cover = funky?.Cover ?? new BandCover[Count];
        var groundBiomes = (Biome[])biomes.Clone();
        var touched = false;
        for (var i = 0; i < Count; i++)
        {
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            var ground = heights[i];
            var water = bed[i] < waterLevel[i] ? waterLevel[i] : int.MinValue;
            var onPath = ranges.Paths?[i] == true;
            foreach (var prow in prows)
            {
                if (!prow.TryColumn(x, z, ground, out var bottom, out var top)
                    || !Fit(ground, onPath, water, ref bottom, top)) continue;
                // A band too short for the prow over a hollow's foot starts at the ground instead, the hollow filled
                if (solid[i] == UInt128.Zero || top > bandBase[i] + 127)
                {
                    bandBase[i] = ground;
                    solid[i] = UInt128.One;
                }
                var rows = Math.Min(top, bandBase[i] + 127) - bottom + 1;
                if (rows <= 0) continue;
                solid[i] |= ((UInt128.One << rows) - UInt128.One) << (bottom - bandBase[i]);
                heights[i] = Math.Max(heights[i], FunkyColumns.TopOf(bandBase[i], solid[i]));
                sealedColumns[i] = true;
                cover[i] = prow.Shape.Layered ? BandCover.LayeredTurf : BandCover.Turf;
                biomes[i] = prow.Shape.Land;
                if (prow.Shape.OnRange) ranges.MarkOnRange(i);
                touched = true;
            }
        }
        if (!touched) return funky;

        var lowest = int.MaxValue;
        for (var i = 0; i < Count; i++)
            if (solid[i] != UInt128.Zero) lowest = Math.Min(lowest, bandBase[i]);
        return new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover, groundBiomes);
    }

    /// <summary>Lifts a run of rock clear of what passes under it: a path's headroom, or the air over water. False when too
    /// little rock is left; a path the prow's top runs on just over is buried instead, so no crust hangs over it.</summary>
    internal static bool Fit(int ground, bool onPath, int water, ref int bottom, int top)
    {
        if (water != int.MinValue) bottom = Math.Max(bottom, water + CliffProwConfig.WaterHeadroom);
        else if (onPath && !IsBuried(ground, top)) bottom = Math.Max(bottom, ground + 1 + CliffProwConfig.PathHeadroom);
        return top - bottom + 1 >= CliffProwConfig.LeastThickness || bottom == ground + 1;
    }

    /// <summary>Whether a path at row <paramref name="ground"/> has no room for a passage under a prow's top.</summary>
    internal static bool IsBuried(int ground, int top) =>
        top - ground < CliffProwConfig.PathHeadroom + CliffProwConfig.LeastThickness;
}
