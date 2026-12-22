using System.Runtime.CompilerServices;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Chunks.Culling;

/// <summary>
/// The meshed chunks' face-to-face visibility sets (<see cref="Chunk.Visibility"/>) and sky-light answers in one flat array
/// around the player, so the cave cull's walk (<see cref="ChunkVisibilityGraph"/>) reads a chunk position with one array
/// read instead of a dictionary probe and a chunk object. A position's cell is its coordinates modulo
/// <see cref="Side"/>, which is wider than the walk reaches, and the cell keeps the position's key: chunks far apart (left
/// behind by a teleport) may share a cell, the last one meshed owns it, and any other position reads as unknown, which
/// the walk treats as open. Filled by a chunk's own mesh upload (<see cref="Chunk.UpdateMesh"/>) and emptied as it leaves
/// its <see cref="ChunkMap"/>; a headless world never fills it, so it never allocates. Main thread only.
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

    private struct Cell
    {
        public long Key;
        public ulong Bits;
    }

    private Cell[]? _cells;

    /// <summary>The cell of a chunk position.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CellOf(int x, int y, int z) =>
        (x & SideMask) << (2 * SideShift) | (y & SideMask) << SideShift | (z & SideMask);

    /// <summary>Records what a chunk's mesh just said of it.</summary>
    internal void Set(Chunk chunk)
    {
        var (x, y, z) = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
        _cells ??= new Cell[CellCount];
        _cells[CellOf(x, y, z)] = new Cell
        {
            Key = ChunkKey.Pack(x, y, z),
            Bits = chunk.Visibility | MeshedBit
                   | (chunk.HasSkyLight is { } sky ? SkyKnownBit | (sky ? SkyBit : 0) : 0),
        };
    }

    /// <summary>The chunk at <paramref name="chunk"/>'s position leaves: the position is unknown again.</summary>
    internal void Clear(Chunk chunk)
    {
        if (_cells == null) return;
        var (x, y, z) = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
        ref var cell = ref _cells[CellOf(x, y, z)];
        if (cell.Key == ChunkKey.Pack(x, y, z)) cell = default;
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
