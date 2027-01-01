using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// The funky terrain's 3D cleanup over one chunk column (<see cref="FunkyTerrain.Build"/>): drops every solid mass
/// that is not joined to the ground and holds fewer than <see cref="FunkyTerrainConfig.MinFloatingCells"/> cells,
/// so the noise leaves big coherent overhangs, arches and the odd large floating chunk instead of confetti, then
/// fills every hollow more than <see cref="FunkyTerrainConfig.MaxAlcoveDepth"/> air steps from open sky (sealed
/// pockets and the deep ends of alcoves), so skylight reaches every alcove that is left and none renders pitch black.
/// Only this chunk column's cells are read. A mass touching the chunk column's side is always kept and air on the
/// side counts as open: its rest may lie in the neighbor, which decides the same way for its own cells, so the rule
/// never cuts a seam at a chunk border.
/// </summary>
internal static class FunkyCleanup
{
    private const int Count = Chunk.Size * Chunk.Size;
    private const byte Air = 0, Solid = 1, Kept = 2, Open = 3;

    // The volume and the flood queue of the thread's last cleanup, reused while they are big enough
    [ThreadStatic] private static byte[]? t_cells;
    [ThreadStatic] private static int[]? t_queue;

    /// <summary>
    /// Clears the small floating masses from the funky columns' <paramref name="solid"/> bands (based at
    /// <paramref name="bandBase"/>) and fills their deep and sealed air pockets. A column whose mask is 0 is plain ground up
    /// to its <paramref name="heights"/> entry; <paramref name="lowest"/> and <paramref name="highest"/> bound every
    /// funky cell. <paramref name="maxAlcoveDepth"/> is how many air steps from open sky a hollow may reach before it is
    /// filled (<see cref="FunkyTerrainConfig.MaxAlcoveDepth"/> by default; a form floating high over open ground, whose
    /// underside is lit from every side, passes more so the air under it stays open).
    /// </summary>
    internal static void Clean(int[] heights, int[] bandBase, UInt128[] solid, int lowest, int highest,
        int maxAlcoveDepth = FunkyTerrainConfig.MaxAlcoveDepth)
    {
        var layers = highest - lowest + 1;
        // Index (y * Count) + column, so the bottom layer is the first Count cells
        var length = layers * Count;
        if (t_cells == null || t_cells.Length < length) (t_cells, t_queue) = (new byte[length], new int[length]);
        var cells = t_cells.AsSpan(0, length);
        cells.Clear();
        for (var i = 0; i < Count; i++)
        {
            var funky = solid[i] != UInt128.Zero;
            for (var k = 0; k < layers; k++)
            {
                var y = lowest + k;
                var isSolid = funky ? FunkyColumns.IsSolid(bandBase[i], solid[i], y) : y <= heights[i];
                if (isSolid) cells[k * Count + i] = Solid;
            }
        }

        var queue = t_queue!;
        // Grounded: everything joined to the bottom layer, which is solid under every funky column
        var tail = 0;
        for (var i = 0; i < Count; i++)
        {
            if (cells[i] != Solid) continue;
            cells[i] = Kept;
            queue[tail++] = i;
        }
        Flood(cells, queue, 0, ref tail, layers, Solid, Kept);

        for (var c = Count; c < cells.Length; c++)
        {
            if (cells[c] != Solid) continue;
            // A floating mass: flood it, then keep it when it is large or reaches the chunk column's side
            cells[c] = Kept;
            var head = tail;
            queue[tail++] = c;
            Flood(cells, queue, head, ref tail, layers, Solid, Kept);
            if (tail - head >= FunkyTerrainConfig.MinFloatingCells || TouchesSide(queue, head, tail)) continue;
            for (var q = head; q < tail; q++)
            {
                cells[queue[q]] = Air;
                Set(queue[q], lowest, bandBase, solid, false);
            }
        }

        // Open air: every cell above its column's top sees the sky, and air on the chunk column's side may open
        // into the neighbor; air within MaxAlcoveDepth steps of either is lit enough to keep
        tail = 0;
        for (var i = 0; i < Count; i++)
        {
            var top = solid[i] != UInt128.Zero ? FunkyColumns.TopOf(bandBase[i], solid[i]) : heights[i];
            var x = i >> Chunk.SizeShift;
            var z = i & Chunk.SizeMask;
            var side = x == 0 || z == 0 || x == Chunk.Size - 1 || z == Chunk.Size - 1;
            for (var k = side ? 0 : Math.Max(0, top + 1 - lowest); k < layers; k++)
            {
                var c = k * Count + i;
                if (cells[c] != Air) continue;
                cells[c] = Open;
                queue[tail++] = c;
            }
        }
        var ringStart = 0;
        for (var step = 0; step < maxAlcoveDepth && ringStart < tail; step++)
        {
            var ringEnd = tail;
            Flood(cells, queue, ringStart, ref tail, layers, Air, Open, ringEnd);
            ringStart = ringEnd;
        }

        // What the flood did not reach is a sealed pocket or the deep end of an alcove, which skylight would leave
        // black: solid
        for (var c = 0; c < cells.Length; c++)
            if (cells[c] == Air) Set(c, lowest, bandBase, solid, true);
    }

    /// <summary>Floods from the queued cells through the 6-neighbors in state <paramref name="from"/>, marking each
    /// <paramref name="to"/>; with <paramref name="end"/> set, expands only the cells queued before it (one ring).</summary>
    private static void Flood(Span<byte> cells, int[] queue, int head, ref int tail, int layers, byte from, byte to,
        int end = -1)
    {
        while (head < (end < 0 ? tail : end))
        {
            var c = queue[head++];
            var column = c & (Count - 1);
            var x = column >> Chunk.SizeShift;
            var z = column & Chunk.SizeMask;
            var k = c >> (2 * Chunk.SizeShift);
            if (x > 0) Visit(cells, queue, ref tail, c - Chunk.Size, from, to);
            if (x < Chunk.Size - 1) Visit(cells, queue, ref tail, c + Chunk.Size, from, to);
            if (z > 0) Visit(cells, queue, ref tail, c - 1, from, to);
            if (z < Chunk.Size - 1) Visit(cells, queue, ref tail, c + 1, from, to);
            if (k > 0) Visit(cells, queue, ref tail, c - Count, from, to);
            if (k < layers - 1) Visit(cells, queue, ref tail, c + Count, from, to);
        }
    }

    private static void Visit(Span<byte> cells, int[] queue, ref int tail, int c, byte from, byte to)
    {
        if (cells[c] != from) return;
        cells[c] = to;
        queue[tail++] = c;
    }

    private static bool TouchesSide(int[] queue, int head, int tail)
    {
        for (var q = head; q < tail; q++)
        {
            var column = queue[q] & (Count - 1);
            var x = column >> Chunk.SizeShift;
            var z = column & Chunk.SizeMask;
            if (x == 0 || z == 0 || x == Chunk.Size - 1 || z == Chunk.Size - 1) return true;
        }
        return false;
    }

    /// <summary>Sets or clears a funky column's band bit for a volume cell (only funky columns hold floating
    /// solid or sealed air, both above the band base).</summary>
    private static void Set(int c, int lowest, int[] bandBase, UInt128[] solid, bool value)
    {
        var column = c & (Count - 1);
        var bit = UInt128.One << (lowest + (c >> (2 * Chunk.SizeShift)) - bandBase[column]);
        solid[column] = value ? solid[column] | bit : solid[column] & ~bit;
    }
}
