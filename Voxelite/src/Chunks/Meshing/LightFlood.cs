using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using VoxelEngine.Effects.Lighting;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The voxel light of one chunk: sky and lamp light flooded through the volume of <see cref="Chunk.LightSize"/> cubed
/// cells around it, so lamps and sky up to <see cref="Chunk.LightBorder"/> blocks away still light its faces. Both
/// spread through the cells that pass light (<see cref="BlockType.PassesLightById"/>) and lose one level a block.
/// <para>
/// The volume is kept as bits, a word per z row, so a flood takes one step a level: the cells beside the ones lit at
/// the level above that pass light and are not lit yet are lit at this one, four rows at a time. Going from the
/// brightest level down, a cell is always reached at its brightest first, whatever the seeds are.
/// </para>
/// <para>
/// Only the <b>read box</b> is written: the chunk's cells and the one cell around them the corner samples reach, the
/// layout of the padded block snapshot. A step at level L therefore needs only the cells within L - 1 steps of that
/// box, since light from farther out is gone before it gets there; the box comes out exactly as from a flood of the
/// whole volume.
/// </para>
/// One per thread (<see cref="MeshScratch.Light"/>), as its boards are reused by every build.
/// </summary>
internal sealed class LightFlood
{
    private const int MaxLevel = 15;
    private const int ColorSlots = BlockLightPalette.MaxSlots;
    private const int RowsPerChunk = Size * Size;

    // A board is one word per z row of the volume (bit z), with a dark row on every side, so a step needs no edge test;
    // the tail is what the last vector of a step can reach past the end
    private const int Stride = LightSize + 2;
    private const int BoardLength = Stride * Stride + 4;

    // The read box's first and last volume coordinate, along every axis
    private const int BoxLow = LightBorder - 1;
    private const int BoxHigh = BoxLow + Padded - 1;

    private static readonly ulong[] Dark = new ulong[BoardLength];

    // Per byte of a board row, its bits as bytes of 0 and 1
    private static readonly ulong[] BitBytes = BuildBitBytes();

    // The cells that pass light, and the ones the running flood has lit
    private readonly ulong[] _passes = new ulong[BoardLength];
    private readonly ulong[] _lit = new ulong[BoardLength];

    // The cells lit at the level above and at this one, per color slot (sun and plain lamps are slot 0)
    private readonly ulong[]?[] _above = new ulong[ColorSlots][];
    private readonly ulong[]?[] _now = new ulong[ColorSlots][];

    // The lamps by level and color slot, and per level which slots have any in this build
    private readonly ulong[]?[] _lamps = new ulong[(MaxLevel + 1) * ColorSlots][];
    private readonly int[] _lampSlots = new int[MaxLevel + 1];

    private readonly ushort[] _rows = new ushort[3 * RowsPerChunk];

    /// <summary>
    /// Fills the read box of <paramref name="sun"/> and <paramref name="block"/> (<see cref="Chunk.PaddedCount"/> cells
    /// each) for the chunk whose lowest row is <paramref name="lowerBoundY"/>. <paramref name="neighbors"/> are the
    /// storages of its 3x3x3 chunks, resolved once per build (<see cref="ChunkMeshBuilder.TryResolveNeighbors"/>); a
    /// missing one reads as air, which only costs a little accuracy in the volume's diagonal corners.
    /// <paramref name="columns"/> are the 3x3 chunk columns (<see cref="ChunkLighting.FillColumns"/>).
    /// <para>
    /// A cell is sky, at the full level, when it lies at or above its column's terrain height and every cell from it to
    /// the top of the volume passes light: nothing generated is solid above that height, canopies and glass pass, and a
    /// roof shades what is under it without changing the height map the far land, water and spawns use.
    /// </para>
    /// <para>
    /// <paramref name="sun"/> holds plain levels, <paramref name="block"/> <c>level | slot &lt;&lt; 4</c>: the lamp
    /// level (<see cref="Chunk.BlockLevelMask"/>) and the <see cref="BlockLightPalette"/> slot of its color, which is
    /// that of the lamp that reaches the cell brightest and the lower slot of two equally bright ones. That is a
    /// function of the lamps alone, so neighboring chunks agree at their seams. Returns whether any lamp in the volume
    /// has a slot other than the default one.
    /// </para>
    /// </summary>
    internal bool Compute(int lowerBoundY, ChunkBlocks?[] neighbors, ColumnTerrain[] columns, byte[] sun, byte[] block)
    {
        Array.Clear(sun, 0, PaddedCount);
        Array.Clear(block, 0, PaddedCount);
        FindPassing(neighbors);

        if (FindSky(columns, lowerBoundY - LightBorder, Board(_above, 0)))
        {
            Write(_above[0]!, MaxLevel, sun);
            Array.Copy(_above[0]!, _lit, BoardLength);
            for (var level = MaxLevel - 1; level > 0 && Spread(0, level, Dark, lit: true); level--)
                Write(_above[0]!, level, sun);
        }

        var colored = FindLamps(neighbors);
        SpreadLamps(block);
        return colored;
    }

    private static ulong[] Board(ulong[]?[] boards, int index) => boards[index] ??= new ulong[BoardLength];

    private static int Row(int x, int y) => (x + 1) * Stride + y + 1;

    // The volume rows of neighborhood index 0, 1 or 2 along an axis and the local coordinate of the first: the last
    // LightBorder cells of the chunk before, all of this one, the first LightBorder of the next
    private static (int Start, int End, int Local) Range(int index) => index switch
    {
        0 => (0, LightBorder, Size - LightBorder),
        1 => (LightBorder, LightBorder + Size, 0),
        _ => (LightBorder + Size, LightSize, 0),
    };

    // A chunk's z row (a bit per cell) where it lies in the volume's row, by its neighborhood index along z
    private static ulong Place(ushort cells, int index) => index switch
    {
        0 => (ulong)cells >> Size - LightBorder,
        1 => (ulong)cells << LightBorder,
        _ => (cells & (1UL << LightBorder) - 1) << LightBorder + Size,
    };

    private void FindPassing(ChunkBlocks?[] neighbors)
    {
        var passes = BlockType.PassesLightById;
        var low = _rows.AsSpan(0, RowsPerChunk);
        var middle = _rows.AsSpan(RowsPerChunk, RowsPerChunk);
        var high = _rows.AsSpan(2 * RowsPerChunk, RowsPerChunk);
        for (var xy = 0; xy < 9; xy++)
        {
            RowsOf(neighbors[xy * 3], low);
            RowsOf(neighbors[xy * 3 + 1], middle);
            RowsOf(neighbors[xy * 3 + 2], high);
            var (x0, x1, localX) = Range(xy / 3);
            var (y0, y1, localY) = Range(xy % 3);
            for (var x = x0; x < x1; x++)
            {
                var row = (localX + x - x0) * Size + localY;
                var board = _passes.AsSpan(Row(x, y0), y1 - y0);
                for (var y = 0; y < board.Length; y++, row++)
                    board[y] = Place(low[row], 0) | Place(middle[row], 1) | Place(high[row], 2);
            }
        }

        void RowsOf(ChunkBlocks? blocks, Span<ushort> rows) => (blocks ?? ChunkBlocks.Air).RowMasks(passes, rows);
    }

    // The volume's sky cells (see Compute), top-down a whole row at a time. False when there are none
    private bool FindSky(ColumnTerrain[] columns, int worldY0, ulong[] sky)
    {
        Array.Clear(sky);
        var any = false;
        // Per volume height, the columns whose lowest cell above the terrain it is
        Span<ulong> starts = stackalloc ulong[LightSize + 1];
        for (var x = 0; x < LightSize; x++)
        {
            starts.Clear();
            var chunkX = x < LightBorder ? 0 : x < LightBorder + Size ? 1 : 2;
            var (startX, _, localX) = Range(chunkX);
            for (var chunkZ = 0; chunkZ < 3; chunkZ++)
            {
                var (z0, z1, localZ) = Range(chunkZ);
                var heights = columns[chunkX * 3 + chunkZ].Heights.AsSpan((localX + x - startX) * Size + localZ, z1 - z0);
                for (var z = 0; z < heights.Length; z++)
                    starts[Math.Clamp(heights[z] - worldY0, 0, LightSize)] |= 1UL << z0 + z;
            }

            var open = (1UL << LightSize) - 1 & ~starts[LightSize];
            for (var y = LightSize - 1; open != 0 && y >= 0; y--)
            {
                open &= _passes[Row(x, y)];
                sky[Row(x, y)] = open;
                any |= open != 0;
                open &= ~starts[y];
            }
        }
        return any;
    }

    // Fills the lamp boards from the neighborhood's emitting blocks. A storage's ids say which it may hold, so a chunk
    // without any costs its palette alone
    private bool FindLamps(ChunkBlocks?[] neighbors)
    {
        Array.Clear(_lampSlots);
        var emission = BlockType.Emission;
        var rows = _rows.AsSpan(0, RowsPerChunk);
        var colored = false;
        for (var slot = 0; slot < neighbors.Length; slot++)
        {
            if (neighbors[slot] is not { } blocks) continue;
            var ids = blocks.IdSpan;
            // A Direct storage's ids are its cells: each is a lamp of its own
            var direct = blocks.Mode == ChunkBlocks.StorageMode.Direct;
            for (var i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                if (emission[id] == 0) continue;
                if (direct)
                {
                    rows.Clear();
                    rows[i >> SizeShift] = (ushort)(1 << (i & SizeMask));
                }
                else blocks.RowMasks(id, rows);
                colored |= AddLamps(slot, id, rows) && BlockType.LightSlot[id] != 0;
            }
        }
        return colored;
    }

    // Adds the cells of one chunk that hold one emitting block. False when none of them lies in the volume
    private bool AddLamps(int slot, ushort id, ReadOnlySpan<ushort> rows)
    {
        int level = BlockType.Emission[id], color = BlockType.LightSlot[id];
        var board = Board(_lamps, level * ColorSlots + color);
        if ((_lampSlots[level] >> color & 1) == 0) Array.Clear(board);
        var any = false;
        var (x0, x1, localX) = Range(slot / 9);
        var (y0, y1, localY) = Range(slot / 3 % 3);
        for (var x = x0; x < x1; x++)
        for (var y = y0; y < y1; y++)
        {
            var cells = Place(rows[(localX + x - x0) * Size + localY + y - y0], slot % 3);
            if (cells == 0) continue;
            board[Row(x, y)] |= cells;
            any = true;
        }
        if (any) _lampSlots[level] |= 1 << color;
        return any;
    }

    // One step a level and color, the lower slot first: it takes a cell both reach
    private void SpreadLamps(byte[] block)
    {
        Array.Clear(_lit);
        var spreading = 0;
        for (var level = MaxLevel; level > 0; level--)
        for (var slots = spreading | _lampSlots[level]; slots != 0; slots &= slots - 1)
        {
            var slot = BitOperations.TrailingZeroCount(slots);
            var lamps = (_lampSlots[level] >> slot & 1) != 0 ? _lamps[level * ColorSlots + slot]! : Dark;
            if (Spread(slot, level, lamps, (spreading >> slot & 1) != 0))
            {
                spreading |= 1 << slot;
                Write(_above[slot]!, level | slot << 4, block);
            }
            else spreading &= ~(1 << slot);
        }
    }

    // Lights the cells of one level and color: those beside the ones it lit at the level above (none unless lit) that
    // pass light, and its own lamps, wherever nothing brighter was. They become the ones above. False when there are none.
    // Rows out of the level's reach keep whatever they held, which no later, nearer step reads
    private bool Spread(int slot, int level, ulong[] lamps, bool lit)
    {
        var next = Board(_now, slot);
        ref var from = ref MemoryMarshal.GetArrayDataReference(lit ? Board(_above, slot) : Dark);
        ref var to = ref MemoryMarshal.GetArrayDataReference(next);
        ref var passes = ref MemoryMarshal.GetArrayDataReference(_passes);
        ref var seeds = ref MemoryMarshal.GetArrayDataReference(lamps);
        ref var done = ref MemoryMarshal.GetArrayDataReference(_lit);
        var any = Vector256<ulong>.Zero;
        var reach = level - 1;
        for (var x = BoxLow - reach; x <= BoxHigh + reach; x++)
        {
            var side = reach - Math.Max(0, Math.Max(BoxLow - x, x - BoxHigh));
            var end = Row(x, BoxHigh + side);
            for (var row = Row(x, BoxLow - side); row <= end; row += Vector256<ulong>.Count)
            {
                var at = (nuint)row;
                var here = Vector256.LoadUnsafe(ref from, at);
                var beside = here << 1 | here >>> 1
                    | Vector256.LoadUnsafe(ref from, at - 1) | Vector256.LoadUnsafe(ref from, at + 1)
                    | Vector256.LoadUnsafe(ref from, at - Stride) | Vector256.LoadUnsafe(ref from, at + Stride);
                var before = Vector256.LoadUnsafe(ref done, at);
                var now = Vector256.AndNot(beside & Vector256.LoadUnsafe(ref passes, at) | Vector256.LoadUnsafe(ref seeds, at), before);
                now.StoreUnsafe(ref to, at);
                (before | now).StoreUnsafe(ref done, at);
                any |= now;
            }
        }
        (_above[slot], _now[slot]) = (next, _above[slot]);
        return any != Vector256<ulong>.Zero;
    }

    // Writes value to the read box's cells of a board. Every cell is lit once, so the bytes are still zero
    private static void Write(ulong[] board, int value, byte[] light)
    {
        var level = (ulong)value;
        for (var x = 0; x < Padded; x++)
        {
            var rows = board.AsSpan(Row(BoxLow + x, BoxLow), Padded);
            for (var y = 0; y < rows.Length; y++)
            {
                var cells = (uint)(rows[y] >> BoxLow) & (1u << Padded) - 1;
                if (cells == 0) continue;
                var bytes = light.AsSpan(x * PaddedSq + y * Padded, Padded);
                MemoryMarshal.Cast<byte, ulong>(bytes)[0] |= BitBytes[cells & 255] * level;
                MemoryMarshal.Cast<byte, ulong>(bytes)[1] |= BitBytes[cells >> 8 & 255] * level;
                MemoryMarshal.Cast<byte, ushort>(bytes)[8] |= (ushort)(BitBytes[cells >> 16] * level);
            }
        }
    }

    private static ulong[] BuildBitBytes()
    {
        var bytes = new ulong[256];
        for (var bits = 0; bits < bytes.Length; bits++)
        for (var bit = 0; bit < 8; bit++)
            if ((bits >> bit & 1) != 0) bytes[bits] |= 1UL << 8 * bit;
        return bytes;
    }
}
