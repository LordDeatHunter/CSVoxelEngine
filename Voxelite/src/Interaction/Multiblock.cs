using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free structure rules for a multiblock: how the cells of its pattern (the anchor block's
/// <see cref="BlockType.Multiblock"/>, a cube of one block or any shape of several) are written into
/// the chunks, how any of them finds the anchor again, and how the whole thing goes back to
/// the blocks it was built from.
///
/// <para>
/// A multiblock is an <b>anchor cell plus its part cells</b>, all real blocks in the chunk
/// storage. The per-block state byte carries the structure: the facing in bits 0-1 and the
/// cell's offset from the volume's low corner, each axis 0..3 (so no structure is longer than four
/// cells), with the offsets' low bits in bits 2-4 and their high bits in bits 5-7 (see
/// <see cref="EncodeState"/>; a 2x2x2 structure therefore reads <c>facing | dx&lt;&lt;2 |
/// dy&lt;&lt;3 | dz&lt;&lt;4</c>). A long, low structure (<see cref="MultiblockPattern.IsLong"/>, a museum pedestal) splits
/// the same six bits otherwise (<see cref="EncodeLongState"/>), so <see cref="MultiblockPattern.StateOf"/> and
/// <see cref="MultiblockPattern.OffsetOf"/> are what everything asks. The facing
/// lives in the low two bits of every cell of the structure, which is exactly what the mesher
/// reads when it picks the anchor's pre-rotated model (see <see cref="MultiblockShape"/>). The anchor
/// is the pattern's first cell as it stands (<see cref="MultiblockPattern.CellsAt"/>): the low corner itself, its
/// state just the facing, unless the shape has no block there. One state read therefore resolves any cell to its anchor.
/// </para>
/// <para>
/// <b>Cells that are not the structure's.</b> The inside of a cube (<see cref="MultiblockCellKind.Inside"/>; the 3x3x3
/// furnace's center) may be built of the block or left empty, so a hollow shell converts as well as a solid cube:
/// <see cref="Convert"/> writes a part there either way, and <see cref="Revert"/> leaves it empty. The converting caller
/// hands a block built there back, so nothing is made or lost by a convert and a revert. A drawn shape's gaps
/// (<see cref="MultiblockCellKind.Outside"/>, <see cref="MultiblockCellKind.Empty"/>) are never written at all.
/// </para>
/// <para>
/// <b>Callers remesh afterwards.</b> <see cref="Convert"/> and <see cref="Revert"/> write through
/// <see cref="Chunk.SetBlockRaw"/> and only collect the chunk positions they touched: the caller
/// runs <see cref="Chunk.RemeshAfterBatchEdit"/> on each (the asynchronous
/// <see cref="ChunkManager.MarkLightDirty"/> rebuild that a felled tree and a blast crater already
/// use, so the far cells refresh a frame or two later) and
/// <see cref="ChunkManager.ImmediateRemeshWithBorders"/> on the clicked or mined cell's chunk so
/// the click frame already shows the change — never a loop of immediate remeshes.
/// </para>
/// </summary>
public static class Multiblock
{
    /// <summary>Packs a cell's facing (0..3) and its offset from the volume's low corner (each 0..3) into the
    /// state byte: the facing in bits 0-1, the offsets' low bits in bits 2-4 and their high bits
    /// in bits 5-7. The state of an anchor in that corner is just its facing.</summary>
    public static byte EncodeState(int facing, int dx, int dy, int dz) =>
        (byte)(facing
            | ((dx & 1) << 2) | ((dy & 1) << 3) | ((dz & 1) << 4)
            | ((dx >> 1) << 5) | ((dy >> 1) << 6) | ((dz >> 1) << 7));

    /// <summary>Unpacks what <see cref="EncodeState"/> wrote.</summary>
    public static void DecodeState(byte state, out int facing, out int dx, out int dy, out int dz)
    {
        facing = state & 3;
        dx = ((state >> 2) & 1) | (((state >> 5) & 1) << 1);
        dy = ((state >> 3) & 1) | (((state >> 6) & 1) << 1);
        dz = ((state >> 4) & 1) | (((state >> 7) & 1) << 1);
    }

    /// <summary><see cref="EncodeState"/> for a long structure (<see cref="MultiblockShape.MaxLength"/> cells along its front,
    /// two high, four deep): the facing in bits 0-1, the offset along the front in bits 2-4, up in bit 5 and across in
    /// bits 6-7. The front runs along x when it faces north or south, along z when it faces west or east.</summary>
    public static byte EncodeLongState(int facing, int dx, int dy, int dz)
    {
        var (along, across) = facing < 2 ? (dx, dz) : (dz, dx);
        return (byte)(facing | (along << 2) | (dy << 5) | (across << 6));
    }

    /// <summary>Unpacks what <see cref="EncodeLongState"/> wrote.</summary>
    public static void DecodeLongState(byte state, out int facing, out int dx, out int dy, out int dz)
    {
        facing = state & 3;
        var (along, across) = ((state >> 2) & 7, state >> 6);
        dy = (state >> 5) & 1;
        (dx, dz) = facing < 2 ? (along, across) : (across, along);
    }

    /// <summary>Whether a block id belongs to a multiblock structure, anchor or part.</summary>
    public static bool IsMultiblockCell(ushort id) =>
        BlockType.ById[id]?.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart;

    /// <summary>
    /// Resolves the anchor of the structure a cell belongs to. An anchor cell resolves to
    /// itself; a part goes by the offset its state carries to where its pattern has the anchor and
    /// then has to find it there, turned the same way, so an orphaned part left behind by a blast
    /// reports false instead of pointing at a stranger.
    /// </summary>
    public static bool TryResolveAnchor(ChunkManager chunks, int x, int y, int z,
        out Vector3 anchor, out int facing, out BlockType? anchorType)
    {
        var types = BlockType.ById;
        anchor = Vector3.Zero;
        facing = 0;
        anchorType = null;

        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return false;
        var type = types[id];
        if (type == null) return false;

        if (type.Renderer == BlockRenderer.Multiblock)
        {
            anchor = new Vector3(x, y, z);
            facing = state & 3;
            anchorType = type;
            return true;
        }

        if (type.Renderer != BlockRenderer.MultiblockPart) return false;

        var owner = types[type.MultiblockAnchorId];
        if (owner?.Multiblock?.CellOf(state) == null) return false;
        var (ax, ay, az) = AnchorCellOf(owner, state, x, y, z);
        if (!chunks.TryGetCell(ax, ay, az, out var candidateId, out var candidateState)
            || candidateId != owner.Id || (candidateState & 3) != (state & 3))
            return false;

        anchor = new Vector3(ax, ay, az);
        facing = state & 3;
        anchorType = owner;
        return true;
    }

    /// <summary>Where the anchor of <paramref name="anchorType"/>'s structure stands, or stood, by the
    /// <paramref name="state"/> of its cell at (x, y, z).</summary>
    public static (int X, int Y, int Z) AnchorCellOf(BlockType anchorType, byte state, int x, int y, int z)
    {
        var (facing, dx, dy, dz) = anchorType.Multiblock!.OffsetOf(state);
        var (ax, ay, az) = anchorType.Multiblock.AnchorAt(facing);
        return (x - dx + ax, y - dy + ay, z - dz + az);
    }

    /// <summary>The block a cell of a structure was built from, by its own id and state byte; 0 when
    /// <paramref name="id"/> is none of a structure's, or for the inside of a cube.</summary>
    public static ushort SourceOf(ushort id, byte state) =>
        BlockType.ById[id] is { } type && (type.Multiblock ?? BlockType.ById[type.MultiblockAnchorId]?.Multiblock) is { } pattern
            ? pattern.CellOf(state)?.RevertedId ?? BlockType.Air
            : BlockType.Air;

    /// <summary>
    /// Whether every cell of the structure still holds exactly what <see cref="Convert"/> wrote.
    /// <paramref name="anyUnloaded"/> tells a broken structure apart from one that merely has a
    /// cell in an unloaded chunk: a sweep must freeze on the second, not revert a structure it
    /// cannot see.
    /// </summary>
    public static bool IsIntact(ChunkManager chunks, Vector3 anchor, int facing, BlockType anchorType,
        out bool anyUnloaded)
    {
        anyUnloaded = false;
        var intact = true;
        var (ax, ay, az) = VoxelCoords.BlockCellOf(anchor);

        foreach (var cell in anchorType.Multiblock!.CellsAt(facing))
        {
            if (!chunks.TryGetCell(ax + cell.X, ay + cell.Y, az + cell.Z, out var id, out var state))
            {
                anyUnloaded = true;
                intact = false;
                continue;
            }

            if (id != (cell.IsAnchor ? anchorType.Id : anchorType.MultiblockPartId) || state != cell.State) intact = false;
        }

        return intact;
    }

    /// <summary>
    /// Writes the structure over its blocks: the anchor in the pattern's first cell and a part in
    /// every other, every cell carrying the facing. Cells in unloaded chunks are skipped (the
    /// caller checked the volume was whole before asking). Touched chunk positions are collected
    /// for the caller's remesh; see the type remark.
    /// </summary>
    public static void Convert(ChunkManager chunks, Vector3 anchor, int facing, BlockType anchorType,
        HashSet<Vector3> touchedChunks)
    {
        var (ax, ay, az) = VoxelCoords.BlockCellOf(anchor);

        foreach (var cell in anchorType.Multiblock!.CellsAt(facing))
        {
            var (x, y, z) = (ax + cell.X, ay + cell.Y, az + cell.Z);
            var chunkPos = VoxelCoords.ChunkPosOf(x, y, z);
            if (!chunks.Chunks.TryGetValue(chunkPos, out var chunk)) continue;

            var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
            chunk.SetBlockRaw(lx, ly, lz, cell.IsAnchor ? anchorType.Id : anchorType.MultiblockPartId, cell.State);
            touchedChunks.Add(chunkPos);
        }
    }

    /// <summary>
    /// Turns the structure back into the blocks it was built from: every cell that still holds
    /// the anchor id or its part id becomes its own block of the pattern with a clean state byte, except
    /// <paramref name="clearedCell"/> (the mined one) and the inside of a cube, which are cleared and unmarked
    /// instead — the mined cell's loot is the caller's business.
    ///
    /// <para>
    /// Cells holding anything else are left alone, air included, so this is safe to call when a
    /// blast already took the anchor cell out: that is how <c>KilnManager</c>'s integrity sweep
    /// cleans up a structure whose anchor is gone and whose parts would otherwise stay as
    /// invisible solid blocks.
    /// </para>
    /// </summary>
    public static void Revert(ChunkManager chunks, Vector3 anchor, int facing, BlockType anchorType,
        Vector3? clearedCell, HashSet<Vector3> touchedChunks)
    {
        var (ax, ay, az) = VoxelCoords.BlockCellOf(anchor);
        var cleared = clearedCell.HasValue ? VoxelCoords.BlockCellOf(clearedCell.Value) : ((int X, int Y, int Z)?)null;

        foreach (var cell in anchorType.Multiblock!.CellsAt(facing))
        {
            var (x, y, z) = (ax + cell.X, ay + cell.Y, az + cell.Z);
            var chunkPos = VoxelCoords.ChunkPosOf(x, y, z);
            if (!chunks.Chunks.TryGetValue(chunkPos, out var chunk)) continue;

            var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
            var existing = chunk.GetLocalBlock(lx, ly, lz);
            if (existing != anchorType.Id && existing != anchorType.MultiblockPartId) continue;

            if (cleared == (x, y, z) || cell.Cell.RevertedId == BlockType.Air)
            {
                chunk.ClearBlockAt(new Vector3(x, y, z));
                chunks.UnmarkPlayerPlaced(x, y, z);
            }
            else
            {
                chunk.SetBlockRaw(lx, ly, lz, cell.Cell.RevertedId, 0);
            }

            touchedChunks.Add(chunkPos);
        }
    }
}
