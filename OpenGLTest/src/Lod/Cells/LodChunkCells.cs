using System;
using VoxelEngine.Chunks;
using VoxelEngine.Map;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// One chunk's far-LOD cells at every level (plans/LOD.md): level 0 is 8x8x8 cells of 2 blocks, halved from the
/// chunk's blocks; level 1 is 4x4x4 cells of 4 blocks and level 2 2x2x2 cells of 8, each halved from the level below
/// by <see cref="LodCellRules.Halve"/>. Fluid cells also keep how high their fluid reaches. Immutable once built and
/// compact: a chunk whose cells are all one block (deep stone, open sea) keeps just that id, any other a block palette
/// with one byte per cell. GL-free and thread-safe.
/// </summary>
internal sealed class LodChunkCells
{
    /// <summary>The number of levels; level <c>l</c> has cells <see cref="CellBlocks"/>(l) blocks on a side.</summary>
    internal const int Levels = 3;

    // Cells per side, first cell of each level in the packed arrays, and the total
    private static readonly int[] SideOf = [8, 4, 2];
    private static readonly int[] OffsetOf = [0, 512, 576];
    internal const int CellCount = 584;

    /// <summary>Cells on a side at <paramref name="level"/>.</summary>
    internal static int Side(int level) => SideOf[level];

    /// <summary>Blocks on a side of one cell at <paramref name="level"/>.</summary>
    internal static int CellBlocks(int level) => Chunk.Size / SideOf[level];

    private readonly ushort _uniform;
    private readonly ushort[]? _palette;
    private readonly byte[]? _index;
    private readonly byte[]? _fluidTop;

    private LodChunkCells(ushort uniform, ushort[]? palette, byte[]? index, byte[]? fluidTop)
    {
        _uniform = uniform;
        _palette = palette;
        _index = index;
        _fluidTop = fluidTop;
    }

    /// <summary>The cell at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) of <paramref name="level"/>; 0 is air.</summary>
    internal ushort Get(int level, int x, int y, int z)
    {
        if (_palette == null) return _uniform;
        return _palette[_index![Cell(level, x, y, z)]];
    }

    /// <summary>How high a fluid cell's fluid reaches above the cell's bottom, in blocks (0 for any other cell).</summary>
    internal int FluidTop(int level, int x, int y, int z) =>
        _fluidTop == null ? (_palette == null && _uniform != 0 && IsFluid(_uniform) ? CellBlocks(level) - 1 : 0)
            : _fluidTop[Cell(level, x, y, z)];

    /// <summary>Whether every cell is <paramref name="id"/> (an all-stone or all-water chunk).</summary>
    internal bool IsUniform(out ushort id)
    {
        id = _uniform;
        return _palette == null;
    }

    /// <summary>The whole chunk as one block, halved once more from the coarsest level by the same rule: the outermost
    /// ring's cell (0 is air), and how high its fluid reaches above the chunk's bottom (0 for any other cell).</summary>
    internal ushort Whole(out byte fluidTop)
    {
        const int level = Levels - 1;
        Span<ushort> cells = stackalloc ushort[8];
        Span<byte> tops = stackalloc byte[8];
        for (var i = 0; i < 8; i++)
        {
            cells[i] = Get(level, i >> 2, i >> 1 & 1, i & 1);
            tops[i] = (byte)FluidTop(level, i >> 2, i >> 1 & 1, i & 1);
        }

        Span<ushort> whole = stackalloc ushort[1];
        Span<byte> top = stackalloc byte[1];
        LodCellRules.Halve(cells, tops, 2, CellBlocks(level), LodConfig.SolidMinOfEightCells, whole, top);
        fluidTop = top[0];
        return whole[0];
    }

    private static int Cell(int level, int x, int y, int z)
    {
        var side = SideOf[level];
        return OffsetOf[level] + (x * side + y) * side + z;
    }

    private static bool IsFluid(ushort id) => MapColors.KindOf(id) == MapCellKind.Fluid;

    /// <summary>
    /// Builds the cells of a chunk holding <paramref name="blocks"/>, or returns null when every cell is air (nothing
    /// to store). <paramref name="above"/> is the chunk over it, whose lowest snow may lie on this one's top row
    /// (<see cref="LodSnow"/>). Reads each storage once; safe on any thread (see <see cref="ChunkBlocks"/>).
    /// </summary>
    internal static LodChunkCells? FromBlocks(ChunkBlocks blocks, ChunkBlocks? above = null)
    {
        var palette = blocks.IdSpan;
        var snowed = LodSnow.IsIn(blocks) || (above != null && LodSnow.IsIn(above));
        if (palette.Length == 1 && (!snowed || palette[0] == 0))
            return palette[0] == 0 ? null : new LodChunkCells(palette[0], null, null, null);

        Span<ushort> dense = stackalloc ushort[Chunk.BlockCount];
        blocks.CopyRun(0, Chunk.BlockCount, dense);
        if (snowed) LodSnow.Settle(dense, above);
        Span<ushort> cells = stackalloc ushort[CellCount];
        Span<byte> tops = stackalloc byte[CellCount];

        var fluid = LodCellRules.Halve(dense, default, Chunk.Size, 1, LodConfig.SolidMinOfEightBlocks,
            cells[..512], tops[..512]);
        fluid |= LodCellRules.Halve(cells[..512], tops[..512], 8, 2, LodConfig.SolidMinOfEightCells,
            cells.Slice(512, 64), tops.Slice(512, 64));
        fluid |= LodCellRules.Halve(cells.Slice(512, 64), tops.Slice(512, 64), 4, 4, LodConfig.SolidMinOfEightCells,
            cells.Slice(576, 8), tops.Slice(576, 8));
        return FromCells(cells, fluid ? tops : default);
    }

    /// <summary>
    /// Packs <see cref="CellCount"/> cells (all levels, level 0 first) and their fluid tops (empty when there is no
    /// fluid) into the compact form, or returns null when every cell is air.
    /// </summary>
    internal static LodChunkCells? FromCells(ReadOnlySpan<ushort> cells, ReadOnlySpan<byte> fluidTops)
    {
        var first = cells[0];
        var uniform = !cells.ContainsAnyExcept(first);
        if (uniform && first == 0) return null;
        if (uniform && (fluidTops.IsEmpty || IsFullFluid(fluidTops)))
            return new LodChunkCells(first, null, null, null);

        Span<ushort> palette = stackalloc ushort[256];
        var count = 0;
        var index = new byte[CellCount];
        for (var i = 0; i < CellCount; i++)
        {
            var at = palette[..count].IndexOf(cells[i]);
            if (at < 0)
            {
                // More than 256 distinct blocks in one chunk's cells cannot happen with 584 cells drawn from blocks
                // that mostly repeat, but a hand-built grid could; the first 256 then stand in for the rest.
                if (count == palette.Length) at = 0;
                else
                {
                    at = count;
                    palette[count++] = cells[i];
                }
            }

            index[i] = (byte)at;
        }

        return new LodChunkCells(0, palette[..count].ToArray(), index, fluidTops.IsEmpty ? null : fluidTops.ToArray());
    }

    // A uniform fluid chunk whose every cell is full needs no per-cell tops: FluidTop answers "full" for it.
    private static bool IsFullFluid(ReadOnlySpan<byte> tops)
    {
        for (var level = 0; level < Levels; level++)
        {
            var full = (byte)(CellBlocks(level) - 1);
            var side = SideOf[level];
            if (tops.Slice(OffsetOf[level], side * side * side).ContainsAnyExcept(full)) return false;
        }

        return true;
    }

    /// <summary>The levels (bit <c>l</c> for level <c>l</c>) on which <paramref name="a"/> and <paramref name="b"/>
    /// differ in any cell's block or fluid top; null is all air. 0 when a re-read chunk changed nothing the LOD shows,
    /// so no region rebuilds for it.</summary>
    internal static int ChangedLevels(LodChunkCells? a, LodChunkCells? b)
    {
        if (ReferenceEquals(a, b)) return 0;
        var mask = 0;
        for (var level = 0; level < Levels; level++)
            if (LevelDiffers(a, b, level))
                mask |= 1 << level;
        return mask;
    }

    private static bool LevelDiffers(LodChunkCells? a, LodChunkCells? b, int level)
    {
        var side = SideOf[level];
        for (var x = 0; x < side; x++)
        for (var y = 0; y < side; y++)
        for (var z = 0; z < side; z++)
            if ((a?.Get(level, x, y, z) ?? 0) != (b?.Get(level, x, y, z) ?? 0) ||
                (a?.FluidTop(level, x, y, z) ?? 0) != (b?.FluidTop(level, x, y, z) ?? 0))
                return true;
        return false;
    }

    /// <summary>Copies every cell (all levels, level 0 first) into <paramref name="cells"/> and the fluid tops into
    /// <paramref name="fluidTops"/>; returns whether any cell holds fluid. For the store's writer.</summary>
    internal bool CopyTo(Span<ushort> cells, Span<byte> fluidTops)
    {
        for (var level = 0; level < Levels; level++)
        {
            var side = SideOf[level];
            for (var x = 0; x < side; x++)
            for (var y = 0; y < side; y++)
            for (var z = 0; z < side; z++)
            {
                var i = Cell(level, x, y, z);
                cells[i] = Get(level, x, y, z);
                fluidTops[i] = (byte)FluidTop(level, x, y, z);
            }
        }

        return fluidTops.ContainsAnyExcept((byte)0);
    }
}
