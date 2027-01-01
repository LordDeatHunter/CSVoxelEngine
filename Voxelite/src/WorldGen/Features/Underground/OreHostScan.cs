using System;
using System.Runtime.Intrinsics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// One host scan of a chunk shared by the ore deposits stamped back to back over its stone (<see cref="OreVeins"/>,
/// PERF G14): instead of each <see cref="OreNoiseLattice.Stamp{TRule}"/> walking all the chunk's cells for its hosts,
/// this records once, per lattice cell, which of its rows (local y within the cell) hold stone and which hold
/// sandstone, and each deposit builds its host-cell mask from that record and its own Y band. A deposit only ever
/// turns stone or sandstone into ore, so after each stamp the lattice cells it wrote in are rescanned, and every
/// mask is exactly the one the deposit's own scan would have built: the same lattice points are sampled and the
/// output is bit for bit the per-deposit stamps'. The mask only has to cover the rule's hosts (each cell is tested
/// against the rule again), so a caller must pass the host rock and band its rule accepts, or wider. The record
/// lives in caller-owned scratch (<see cref="RowCount"/> entries, usually on the stack), so it is thread-safe.
/// </summary>
internal readonly ref struct OreHostScan
{
    /// <summary>The scratch length <see cref="OreHostScan(ushort[], Span{uint})"/> needs: one entry per lattice cell.</summary>
    public const int RowCount = OreNoiseLattice.HostCellCount;

    private const int Stride = OreNoiseLattice.Stride;
    private const int Mask = Stride - 1;
    private const int Cells = Chunk.Size / Stride;

    private static readonly ushort StoneBlock = ContentRegistry.RequireBlock("stone").Id;
    private static readonly ushort SandstoneBlock = ContentRegistry.RequireBlock("sandstone").Id;

    // Per lattice cell: bit r is set when its row r holds stone, bit Stride + r when it holds sandstone
    // (a stride divides the chunk size, so 2 * Stride bits always fit a uint)
    private readonly Span<uint> _rows;

    /// <summary>Scans <paramref name="blocks"/> into <paramref name="rows"/> (<see cref="RowCount"/> long).</summary>
    public OreHostScan(ushort[] blocks, Span<uint> rows)
    {
        _rows = rows[..RowCount];
        _rows.Clear();
        if (Chunk.Size != Vector256<ushort>.Count)
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                Record(blocks[Chunk.Idx(x, y, z)], x, y, z);
            return;
        }

        // A z row of the chunk is one vector (z is the innermost index): compare it whole against both rocks
        var stone = Vector256.Create(StoneBlock);
        var sandstone = Vector256.Create(SandstoneBlock);
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        {
            var row = Vector256.LoadUnsafe(ref blocks[Chunk.Idx(x, y, 0)]);
            var stoneZs = Vector256.Equals(row, stone).ExtractMostSignificantBits();
            var sandstoneZs = Vector256.Equals(row, sandstone).ExtractMostSignificantBits();
            if ((stoneZs | sandstoneZs) == 0) continue;

            RecordRow(stoneZs, sandstoneZs, x, y);
        }
    }

    /// <summary>Records one z row (<paramref name="x"/>, <paramref name="y"/>) from the bit masks of the z holding
    /// stone and sandstone.</summary>
    private void RecordRow(uint stoneZs, uint sandstoneZs, int x, int y)
    {
        const uint cellZs = (1u << Stride) - 1;
        var stoneBit = 1u << (y & Mask);
        var sandstoneBit = 1u << (Stride + (y & Mask));
        var first = OreNoiseLattice.CellOf(x, y, 0);
        for (var cz = 0; cz < Cells; cz++)
        {
            var shift = cz * Stride;
            if (((stoneZs >> shift) & cellZs) != 0) _rows[first + cz] |= stoneBit;
            if (((sandstoneZs >> shift) & cellZs) != 0) _rows[first + cz] |= sandstoneBit;
        }
    }

    /// <summary>
    /// Stamps one deposit (<see cref="OreNoiseLattice.StampHostCells{TRule}(ushort[], OpenSimplex2Batch, float, int, int, int, TRule, ReadOnlySpan{bool})"/>)
    /// over the lattice cells holding stone (and sandstone when <paramref name="sandstoneHosts"/>) at a local y in
    /// <paramref name="minLocalY"/>..<paramref name="maxLocalY"/>, then rescans the cells it wrote in.
    /// </summary>
    public void Stamp<TRule>(ushort[] blocks, OpenSimplex2Batch noise, float threshold,
        int worldX0, int worldY0, int worldZ0, TRule rule, bool sandstoneHosts, int minLocalY, int maxLocalY)
        where TRule : struct, IOreLatticeRule
    {
        Span<bool> hostCells = stackalloc bool[RowCount];
        if (!HostCells(sandstoneHosts, minLocalY, maxLocalY, hostCells)) return;

        Span<bool> written = stackalloc bool[RowCount];
        OreNoiseLattice.StampHostCells(blocks, noise, threshold, worldX0, worldY0, worldZ0, rule, hostCells, written);
        for (var cell = 0; cell < RowCount; cell++)
            if (written[cell]) Rescan(blocks, cell);
    }

    /// <summary>Marks the lattice cells holding a host row in the band; whether any does.</summary>
    private bool HostCells(bool sandstoneHosts, int minLocalY, int maxLocalY, Span<bool> hostCells)
    {
        var any = false;
        for (var cy = 0; cy < Cells; cy++)
        {
            // The rows of this lattice layer inside the band, as a bit mask
            var lo = Math.Max(minLocalY - cy * Stride, 0);
            var hi = Math.Min(maxLocalY - cy * Stride, Mask);
            if (lo > hi) continue;

            var band = (uint)((1L << (hi + 1)) - (1L << lo));
            var wanted = sandstoneHosts ? band | band << Stride : band;
            for (var cx = 0; cx < Cells; cx++)
            for (var cz = 0; cz < Cells; cz++)
            {
                var cell = OreNoiseLattice.CellOf(cx * Stride, cy * Stride, cz * Stride);
                if ((_rows[cell] & wanted) == 0) continue;

                hostCells[cell] = true;
                any = true;
            }
        }

        return any;
    }

    /// <summary>Records the rows of lattice cell <paramref name="cell"/> again from its blocks.</summary>
    private void Rescan(ushort[] blocks, int cell)
    {
        _rows[cell] = 0;
        var x0 = cell / (Cells * Cells) * Stride;
        var y0 = cell / Cells % Cells * Stride;
        var z0 = cell % Cells * Stride;
        for (var x = x0; x < x0 + Stride; x++)
        for (var y = y0; y < y0 + Stride; y++)
        for (var z = z0; z < z0 + Stride; z++)
            Record(blocks[Chunk.Idx(x, y, z)], x, y, z);
    }

    private void Record(ushort block, int x, int y, int z)
    {
        if (block == StoneBlock) _rows[OreNoiseLattice.CellOf(x, y, z)] |= 1u << (y & Mask);
        else if (block == SandstoneBlock) _rows[OreNoiseLattice.CellOf(x, y, z)] |= 1u << (Stride + (y & Mask));
    }
}
