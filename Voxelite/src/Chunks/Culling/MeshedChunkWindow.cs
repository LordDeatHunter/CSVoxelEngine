using System;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Chunks.Culling;

/// <summary>
/// The meshed chunks' face-to-face visibility sets (<see cref="Chunk.Visibility"/>), sky-light answers and whether each
/// shows in full, in one flat array around the player, so the cave cull's walk (<see cref="ChunkVisibilityGraph"/>) and the
/// LOD cover (<c>LodCoverPass</c>) read a chunk position with one array read instead of a dictionary probe and a chunk object. A position's cell is its coordinates modulo
/// <see cref="Side"/>, which is wider than the walk reaches, and the cell keeps the position's key: chunks far apart (left
/// behind by a teleport) may share a cell, the last one meshed owns it, and any other position reads as unknown, which
/// the walk treats as open. Filled by a chunk's own mesh upload (<see cref="Chunk.UpdateMesh"/>) and the end of its fade-in,
/// and emptied as it leaves its <see cref="ChunkMap"/>; a headless world never fills it, so it never allocates. Main thread only.
/// </summary>
internal sealed class MeshedChunkWindow
{
    private const int SideShift = 6;
    private const int SideMask = Side - 1;

    /// <summary>Chunk positions along each axis before the cells repeat.</summary>
    internal const int Side = 1 << SideShift;

    /// <summary>How many cells there are: every <see cref="CellOf"/> lies below it.</summary>
    internal const int CellCount = Side * Side * Side;

    // Above the visibility set's 36 bits: the cell is filled, and the chunk's Chunk.HasSkyLight (known, and its value)
    private const ulong MeshedBit = 1UL << 63;
    private const ulong SkyKnownBit = 1UL << 62;
    private const ulong SkyBit = 1UL << 61;
    private const ulong ShownBit = 1UL << 60;

    private struct Cell
    {
        public long Key;
        public ulong Bits;
    }

    private Cell[]? _cells;

    // The chunk columns, modulo Side, where a position's IsShownInFull may have changed: a word an x, a bit a z
    private readonly ulong[] _changedColumns = new ulong[Side];

    /// <summary>Whether <see cref="IsShownInFull"/> may answer differently anywhere since
    /// <see cref="ForgetChangedColumns"/>.</summary>
    internal bool HasChangedColumns { get; private set; }

    /// <summary>
    /// Whether that is so in one of the <paramref name="span"/> x <paramref name="span"/> chunk columns from
    /// (<paramref name="x"/>, <paramref name="z"/>) on, a multiple of the span, which divides <see cref="Side"/>. A column
    /// <see cref="Side"/> away counts too.
    /// </summary>
    internal bool ChangedWithin(int x, int z, int span)
    {
        var mask = (span == Side ? ulong.MaxValue : (1UL << span) - 1) << (z & SideMask);
        for (var i = 0; i < span; i++)
            if ((_changedColumns[x + i & SideMask] & mask) != 0)
                return true;
        return false;
    }

    /// <summary>The changes so far were handled.</summary>
    internal void ForgetChangedColumns()
    {
        if (!HasChangedColumns) return;
        HasChangedColumns = false;
        Array.Clear(_changedColumns);
    }

    private void NoteChanged(int x, int z)
    {
        HasChangedColumns = true;
        _changedColumns[x & SideMask] |= 1UL << (z & SideMask);
    }

    /// <summary>The cell of a chunk position.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CellOf(int x, int y, int z) =>
        (x & SideMask) << (2 * SideShift) | (y & SideMask) << SideShift | (z & SideMask);

    /// <summary>Records what a chunk's mesh just said of it, or that it faded in.</summary>
    internal void Set(Chunk chunk)
    {
        var (x, y, z) = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
        _cells ??= new Cell[CellCount];
        ref var cell = ref _cells[CellOf(x, y, z)];
        var before = cell;
        cell = new Cell
        {
            Key = ChunkKey.Pack(x, y, z),
            Bits = chunk.Visibility | MeshedBit | (chunk.IsShownInFull ? ShownBit : 0)
                   | (chunk.HasSkyLight is { } sky ? SkyKnownBit | (sky ? SkyBit : 0) : 0),
        };
        if (before.Key != cell.Key || ((before.Bits ^ cell.Bits) & ShownBit) != 0) NoteChanged(x, z);
    }

    /// <summary>The chunk at <paramref name="chunk"/>'s position leaves: the position is unknown again.</summary>
    internal void Clear(Chunk chunk)
    {
        if (_cells == null) return;
        var (x, y, z) = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
        ref var cell = ref _cells[CellOf(x, y, z)];
        if ((cell.Bits & MeshedBit) == 0 || cell.Key != ChunkKey.Pack(x, y, z)) return;
        if ((cell.Bits & ShownBit) != 0) NoteChanged(x, z);
        cell = default;
    }

    /// <summary><see cref="Chunk.IsShownInFull"/> of the chunk at a position; false when none is known there.</summary>
    internal bool IsShownInFull(int x, int y, int z)
    {
        if (_cells is not { } cells) return false;
        ref readonly var cell = ref cells[CellOf(x, y, z)];
        return (cell.Bits & ShownBit) != 0 && cell.Key == ChunkKey.Pack(x, y, z);
    }

    /// <summary>The visibility set and sky answer of the meshed chunk at a position; false when none is known there.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGet(int x, int y, int z, out ulong set, out bool? sky)
    {
        if (_cells is { } cells)
        {
            ref readonly var cell = ref cells[CellOf(x, y, z)];
            if ((cell.Bits & MeshedBit) != 0 && cell.Key == ChunkKey.Pack(x, y, z))
            {
                set = cell.Bits & ChunkVisibility.All;
                sky = (cell.Bits & SkyKnownBit) == 0 ? null : (cell.Bits & SkyBit) != 0;
                return true;
            }
        }

        set = ChunkVisibility.All;
        sky = null;
        return false;
    }
}
