using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;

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
    /// half of a two-cell block, and the cell's own block for anything else.
    /// </summary>
    public static ushort IdAt(ChunkManager chunks, int x, int y, int z, out Vector3 anchor) =>
        Multiblock.TryResolveAnchor(chunks, x, y, z, out anchor, out _, out var anchorType)
            ? anchorType!.Id
            : TallBlock.LowerOf(chunks.GetBlockGlobal(x, y, z));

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
    /// The boxes of the whole object the cell (x, y, z), holding <paramref name="id"/>, belongs to, local to that cell:
    /// its own (<see cref="BlockShape.BoxesAt"/>), then, for a half of a two-cell block, the other half's where they
    /// stand, so the outline, the crack overlay and the pop cover both. The cell's own boxes come first, so an index into
    /// them stays valid.
    /// </summary>
    public static BlockHitbox[] BoxesAt(ChunkManager chunks, ushort id, int x, int y, int z)
    {
        var own = BlockShape.BoxesAt(id, chunks, x, y, z);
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
