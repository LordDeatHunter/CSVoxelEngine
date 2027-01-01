using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>
/// Cuts the mountain passages (<see cref="MountainPassages"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute(int, int)"/>. In front of a mouth the ground is taken down to the floor, so the sun
/// lights it; under the rock the height stays and the way is opened in the column's band (<see cref="FunkyColumns"/>), as the
/// ranges' hollows are. The columns of the way and of the walls beside it are sealed, their bands reaching
/// <see cref="PassageConfig.SealDepth"/> rows under the floor, and no cave mouth opens on any of them. It only ever takes
/// rock out from under a roof of <see cref="PassageConfig.MinRoof"/> rows, so nothing floats.
/// </summary>
internal static class PassageColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    [ThreadStatic] private static List<MountainPassage>? t_sites;

    /// <summary><paramref name="funky"/> with the passages cut in: itself, its arrays extended in place, or a new set.</summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, float[] entrance, FunkyColumns? funky,
        out PassageCells? cells)
    {
        cells = null;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var sites = t_sites ??= [];
        sites.Clear();
        if (!MountainPassages.Gather(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sites)) return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var cover = funky?.Cover ?? new BandCover[Count];
        var lowest = funky?.LowestBase ?? int.MaxValue;
        for (var i = 0; i < Count; i++)
        {
            var cell = CellAt(sites, worldX0 + (i >> Chunk.SizeShift), worldZ0 + (i & Chunk.SizeMask), heights[i]);
            if (cell.Part == PassagePart.None) continue;
            entrance[i] = 0f;
            if (cell.Part == PassagePart.Open)
            {
                heights[i] = cell.Floor;
                solid[i] = UInt128.Zero;
            }
            else
            {
                // A wall lower than the floor's seal has nothing to keep shut
                var foot = cell.Floor - PassageConfig.SealDepth;
                if (heights[i] <= foot || heights[i] - foot > 127) continue;
                var rock = solid[i] == UInt128.Zero ? Ones(heights[i] - foot + 1) : Rebased(solid[i], bandBase[i], foot);
                if (cell.Part == PassagePart.Roofed)
                {
                    rock &= ~(Ones(cell.Top - cell.Floor) << (cell.Floor + 1 - foot));
                    // A range's own hollow over the way leaves the roof whole
                    rock |= Ones(PassageConfig.MinRoof) << (cell.Top + 1 - foot);
                }
                if (solid[i] == UInt128.Zero) cover[i] = BandCover.CapOnly;
                bandBase[i] = foot;
                solid[i] = rock;
                sealedColumns[i] = true;
                lowest = Math.Min(lowest, foot);
            }
            (cells ??= new PassageCells(Count)).Set(i, cell, heights[i]);
        }
        return lowest == int.MaxValue ? funky : new FunkyColumns(bandBase, solid, lowest, sealedColumns, cover);
    }

    // The passage that opens the column, or failing that the one whose wall it is
    private static PassageCell CellAt(List<MountainPassage> sites, int x, int z, int height)
    {
        var best = default(PassageCell);
        foreach (var site in sites)
        {
            var cell = site.At(x, z, height);
            if (cell.Part > best.Part) best = cell;
        }
        return best;
    }

    private static UInt128 Ones(int rows) => (UInt128.One << rows) - UInt128.One;

    // A band that starts at another row: the rows under its old foot are rock
    private static UInt128 Rebased(UInt128 rock, int from, int to) =>
        to >= from ? (rock >> (to - from)) | UInt128.One : (rock << (from - to)) | Ones(from - to);
}
