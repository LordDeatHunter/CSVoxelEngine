using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction.Outlines;
using VoxelEngine.Interaction.Wheels;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free: which object a world cell belongs to. A block that fills several cells (a multiblock's anchor and
/// parts, the two halves of a door or a waystone) is one object to the player, so everything that names or draws
/// "the block under the crosshair" asks here instead of reading the cell's own id, and a new kind of multi-cell
/// block is taught to this one place.
/// </summary>
public static class WholeBlock
{
    /// <summary>
    /// The id of the object the cell (x, y, z) belongs to: a multiblock's anchor for any of its cells (with
    /// <paramref name="anchor"/> its anchor cell, which is only set for a multiblock), the lower half for either
    /// half of a two-cell block, the hub for any cell of a big wheel, and the cell's own block for anything else.
    /// </summary>
    public static ushort IdAt(ChunkManager chunks, int x, int y, int z, out Vector3 anchor) =>
        Multiblock.TryResolveAnchor(chunks, x, y, z, out anchor, out _, out var anchorType)
            ? anchorType!.Id
            : chunks.GetBlockGlobal(x, y, z) is var id && WheelShape.IsWheelCell(id)
                ? WheelShape.HubBlockOf(id)
                : TallBlock.LowerOf(id);

    /// <summary>
    /// The other half of the two-cell block (<see cref="TallBlock"/>) whose half stands in the cell (x, y, z), when it
    /// stands in its own cell too. False for every other block and for a half left alone.
    /// </summary>
    public static bool TryGetOtherHalf(ChunkManager chunks, int x, int y, int z, out Vector3 other, out ushort otherId)
    {
        other = default;
        otherId = 0;
        return chunks.TryGetCell(x, y, z, out var id, out var state)
               && TallBlock.TryGetPartner(id, state, new Vector3(x, y, z), out other, out otherId)
               && chunks.TryGetCell((int)other.X, (int)other.Y, (int)other.Z, out var there, out _) && there == otherId;
    }

    /// <summary>
    /// The one outline of the whole object the cell (x, y, z), holding <paramref name="id"/>, belongs to, local to that cell
    /// and the same from every cell of it: a formed multiblock by the boxes of all its cells, a big wheel by its round
    /// disc, anything else by <see cref="BoxesAt"/> (<paramref name="boxes"/>, when the caller has them already).
    /// </summary>
    public static OutlineShape OutlineAt(ChunkManager chunks, ushort id, int x, int y, int z, BlockHitbox[]? boxes = null)
    {
        var cell = new Vector3(x, y, z);
        if (WheelShape.IsWheelCell(id))
        {
            var (hx, hy, hz) = WheelCells.HubAt(chunks, (x, y, z));
            return OutlineShape.OfWheel(WheelShape.AxisOf(id, chunks.GetStateGlobal(x, y, z)), new Vector3(hx, hy, hz) - cell);
        }
        if (!Multiblock.TryResolveAnchor(chunks, x, y, z, out var anchor, out _, out var type))
            return OutlineShape.Of(boxes ?? BoxesAt(chunks, id, x, y, z));

        List<BlockHitbox> all = [];
        foreach (var (dx, dy, dz) in Multiblock.Offsets(type!.MultiblockSize))
        {
            var part = anchor + new Vector3(dx, dy, dz);
            var (px, py, pz) = part.BlockCell();
            // A part a blast took is no longer there to outline
            if (!Multiblock.IsMultiblockCell(chunks.GetBlockGlobal(px, py, pz))) continue;
            foreach (var box in BlockShape.BoxesAt(chunks.GetBlockGlobal(px, py, pz), chunks, px, py, pz))
                all.Add(new BlockHitbox(box.Min + part - cell, box.Max + part - cell));
        }
        return OutlineShape.Of([.. all]);
    }

    /// <summary>
    /// The boxes of the whole object the cell (x, y, z), holding <paramref name="id"/>, belongs to, local to that cell:
    /// its own (<see cref="BlockShape.BoxesAt"/>), then, for a half of a two-cell block, the other half's where they
    /// stand, or for a cell of a big wheel every other cell's of it, so the face highlight, the crack overlay and the pop cover it
    /// all. The cell's own boxes come first, so an index into them stays valid.
    /// </summary>
    public static BlockHitbox[] BoxesAt(ChunkManager chunks, ushort id, int x, int y, int z)
    {
        var own = BlockShape.BoxesAt(id, chunks, x, y, z);
        if (WheelShape.IsWheelCell(id))
        {
            List<BlockHitbox> disc = [.. own];
            foreach (var cell in WheelCells.OthersOf(chunks, id, chunks.GetStateGlobal(x, y, z), new Vector3(x, y, z), out _))
            {
                var (cx, cy, cz) = cell.BlockCell();
                var apart = cell - new Vector3(x, y, z);
                foreach (var box in BlockShape.BoxesAt(chunks.GetBlockGlobal(cx, cy, cz), chunks, cx, cy, cz))
                    disc.Add(new BlockHitbox(box.Min + apart, box.Max + apart));
            }
            return [.. disc];
        }
        if (!TryGetOtherHalf(chunks, x, y, z, out var other, out var otherId)) return own;
        var offset = other - new Vector3(x, y, z);
        var theirs = BlockShape.BoxesAt(otherId, chunks, (int)other.X, (int)other.Y, (int)other.Z);
        var all = new BlockHitbox[own.Length + theirs.Length];
        own.CopyTo(all, 0);
        for (var i = 0; i < theirs.Length; i++)
            all[own.Length + i] = new BlockHitbox(theirs[i].Min + offset, theirs[i].Max + offset);
        return all;
    }
}
