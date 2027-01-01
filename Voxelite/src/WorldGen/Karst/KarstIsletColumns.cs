using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Karst;

/// <summary>
/// Folds the karst islets (<see cref="KarstIslets"/>) into one chunk column inside <see cref="TerrainGenerator.Compute"/>,
/// after the other funky forms: every column an islet's outline holds whose water stands at the islet's level gets a
/// band (<see cref="FunkyColumns"/>) solid from its floor up to the islet's cap, with the rim's waterline notch left
/// open (the sea fills its lower cell, the cells over the water stay air under the overhang). The band is sealed (no
/// cave opens into an islet), its soil is the thin <see cref="KarstConfig.CapSoil"/>, so the cap wears grass straight
/// on the rock while the walls stay bare (the cliff strata band them), and a sea islet's column takes its land biome,
/// so the fill, the ground cover and the map treat its top as the coast's land. The column keeps its bed, so the fill
/// still floods the notch. A column already banded by another form, or whose water is not the islet's, is left alone.
/// The identity on every chunk column no islet reaches and in a Legacy world.
/// </summary>
internal static class KarstIsletColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    // The deepest a band reaches under its cap; cells below the band are solid anyway
    private const int MaxBandDepth = 120;

    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, int[] bed, int[] waterLevel,
        byte[] dirtDepth, Biome[] biomes, FunkyColumns? funky)
    {
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var islets = new List<KarstIslet>();
        if (!KarstIslets.Gather(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, islets))
            return funky;

        int[]? bandBase = null;
        UInt128[]? solid = null;
        bool[]? sealedColumns = null;
        for (var i = 0; i < Count; i++)
        {
            if (funky is not null && funky.Solid[i] != UInt128.Zero) continue;
            var level = waterLevel[i];
            if (bed[i] >= level) continue;
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            foreach (var islet in islets)
            {
                if (islet.Level != level || !islet.TryColumn(x, z, out var top, out var notched)) continue;
                var floor = Math.Max(heights[i], top - MaxBandDepth);
                if (top <= floor) break;

                var bits = (UInt128.One << (top - floor + 1)) - UInt128.One;
                if (notched)
                    for (var y = level; y <= level + islet.NotchHeight; y++)
                        if (y > floor) bits &= ~(UInt128.One << (y - floor));

                bandBase ??= funky?.Base ?? new int[Count];
                solid ??= funky?.Solid ?? new UInt128[Count];
                sealedColumns ??= funky?.Sealed ?? new bool[Count];
                bandBase[i] = floor;
                solid[i] = bits;
                sealedColumns[i] = true;
                heights[i] = top;
                dirtDepth[i] = KarstConfig.CapSoil;
                biomes[i] = islet.Land;
                break;
            }
        }
        if (solid is null) return funky;

        var lowest = int.MaxValue;
        for (var i = 0; i < Count; i++)
            if (solid[i] != UInt128.Zero) lowest = Math.Min(lowest, bandBase![i]);
        return new FunkyColumns(bandBase!, solid, lowest, sealedColumns, funky?.Cover);
    }
}
