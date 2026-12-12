using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Spires;

/// <summary>
/// Folds the funky spires (<see cref="SpireSites"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute"/>. A spire is not a heightmap shape (a horn overhangs, the ground under it stays
/// open), so its cells go into the funky terrain's per-column bands (<see cref="FunkyColumns"/>): each covered column's
/// band starts at its ground (or keeps the funky band it already has) and gains the forms' solid cells, OR-ed in. A
/// column holding river or lake water keeps no spire cell up to <see cref="SpireConfig.WaterHeadroom"/> over its
/// water, so the water fills and flows under an overhang as before. <see cref="FunkyCleanup"/> then drops the stray
/// flecks and fills the dark pockets exactly as it does for the funky terrain, and every banded column's height is
/// raised to its band's real top, so the fill (<see cref="FunkyTerrain.FillColumn"/>: grass on every exposed top, soil
/// under it, stone faces), the strata, the far LOD, the trees and the skylight all see the spires with no hook of their
/// own. The identity on every chunk column no form reaches.
/// </summary>
internal static class SpireColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<SweptForm>? _forms;

    /// <summary>
    /// The chunk column's bands with the spires folded in: <paramref name="funky"/> itself (its arrays extended in
    /// place) or a new set, or <paramref name="funky"/> unchanged when no spire reaches the chunk column. Raises the
    /// height of every column the spires touch to its band's top.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, int[] bed, int[] waterLevel,
        FunkyColumns? funky)
    {
        if (!SpireSites.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var forms = _forms ??= new List<SweptForm>();
        forms.Clear();
        if (!SpireSites.FormsMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, forms))
            return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var touched = false;
        for (var i = 0; i < Count; i++)
        {
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            var banded = solid[i] != UInt128.Zero;
            var b = banded ? bandBase[i] : heights[i];
            var bits = UInt128.Zero;
            foreach (var form in forms)
                if (form.MayCover(x, z)) bits |= form.Bits(x, z, b);
            bits = ClearWater(bits, b, bed[i], waterLevel[i]);
            if (bits == UInt128.Zero) continue;
            if (!banded) bandBase[i] = b;
            solid[i] |= bits | UInt128.One;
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
        FunkyCleanup.Clean(heights, bandBase, solid, lowest, highest);

        for (var i = 0; i < Count; i++)
        {
            if (solid[i] == UInt128.Zero) continue;
            // The cleanup may have sealed a pocket under the water's surface: the water keeps it
            solid[i] = ClearWater(solid[i], bandBase[i], bed[i], waterLevel[i]) | UInt128.One;
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
        }
        return new FunkyColumns(bandBase, solid, lowest);
    }

    // A wet column (its bed under its level) keeps no band cell above its base up to WaterHeadroom over the water
    private static UInt128 ClearWater(UInt128 bits, int bandBase, int bed, int level)
    {
        if (bed >= level) return bits;
        var cells = level + SpireConfig.WaterHeadroom - bandBase;
        if (cells <= 0) return bits;
        var mask = cells >= 127 ? UInt128.MaxValue : (UInt128.One << (cells + 1)) - UInt128.One;
        return bits & ~(mask & ~UInt128.One);
    }
}
