using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free support rule of the <see cref="BlockType.NeedsSupport"/> blocks, shared by placement,
/// every path that pops an unsupported block (mining, blasts, felling) and the tests: which
/// neighbor holds a cell up. A floor block (a pebble pile, a flower, a floor torch) stands on the
/// cell below; a <see cref="BlockType.SupportAttached"/> block (a wall torch) hangs off the cell
/// behind its front, opposite the horizontal facing in its state byte's low two bits; a
/// <see cref="BlockType.SupportAbove"/> block (a hanging lantern) hangs from the cell above it,
/// so it is only placed against a block's underside, or wherever a solid block stands over it.
/// </summary>
public static class BlockSupport
{
    /// <summary>
    /// The cell holding up a support-fragile <paramref name="blockId"/> with state byte
    /// <paramref name="state"/> at <paramref name="cell"/>; false for a block that needs no support.
    /// </summary>
    public static bool TryGetSupportCell(ushort blockId, byte state, Vector3 cell, out Vector3 support)
    {
        if (BlockType.ById[blockId] is not { NeedsSupport: true } type)
        {
            support = default;
            return false;
        }

        support = cell + SupportOffset(type, state);
        return true;
    }

    /// <summary>Offset from a support-fragile block's cell to the cell holding it up: down for a
    /// floor block, back through the wall for an attached one (the opposite of its front), and up
    /// for a hanging one; a block mounted on any face away from that face; a block that hangs or stands says which in its state's low bit.</summary>
    public static Vector3 SupportOffset(BlockType type, byte state) =>
        type.FacesAny ? -FaceMount.NormalOf(state)
        : type.HangsOrStands ? ((state & 1) != 0 ? -Vector3.UnitY : Vector3.UnitY)
        : type.SupportAttached ? -Chunk.CubeFaces[state & 3].normal
        : type.SupportAbove ? Vector3.UnitY
        : -Vector3.UnitY;

    /// <summary>Whether the block at <paramref name="cell"/> is held up by the cell
    /// <paramref name="holder"/>, i.e. loses its support when that cell is emptied.</summary>
    public static bool IsHeldUpBy(ushort blockId, byte state, Vector3 cell, Vector3 holder) =>
        TryGetSupportCell(blockId, state, cell, out var support) && support == holder;

    /// <summary>
    /// Where a placement of <paramref name="blockId"/> aimed at the cell <paramref name="hit"/> lands when that cell
    /// holds the same chaining block (<see cref="BlockType.HangsFromItself"/>, a rope against a rope): the first cell
    /// under the chain's lowest, at most <see cref="MaxChainCells"/> down. False for every other pairing, which places
    /// against the hit face as usual.
    /// </summary>
    public static bool TryChainEnd(ushort blockId, Vector3 hit, ChunkManager chunks, out Vector3 end)
    {
        end = hit;
        if (BlockType.ById[blockId] is not { HangsFromItself: true }) return false;
        int x = (int)hit.X, y = (int)hit.Y, z = (int)hit.Z;
        if (chunks.GetBlockGlobal(x, y, z) != blockId) return false;
        for (var i = 0; i < MaxChainCells && chunks.GetBlockGlobal(x, y - 1, z) == blockId; i++) y--;
        end = new Vector3(x, y - 1, z);
        return true;
    }

    /// <summary>How far down a chain <see cref="TryChainEnd"/> follows.</summary>
    public const int MaxChainCells = 128;

    /// <summary>Whether the block <paramref name="holderId"/> (with state <paramref name="holderState"/>) may hold up a
    /// newly placed support-fragile <paramref name="blockId"/>: any solid block, a block of its
    /// <see cref="BlockType.SupportKin"/> family (a stalactite's middle over its tip), or only a full block face for a
    /// <see cref="BlockType.SupportFullFace"/> block (a torch).</summary>
    public static bool CanHold(ushort blockId, ushort holderId, byte holderState) =>
        BlockType.ById[blockId] is { SupportBlockId: not 0 } named
            ? holderId == named.SupportBlockId
            : holderId == blockId && BlockType.ById[blockId] is { HangsFromItself: true }
            ? true
            : BlockType.ById[blockId] is { SupportKin: { } kin } && BlockType.ById[holderId]?.SupportKin == kin
            ? true
            : BlockType.ById[blockId] is { SupportFullFace: true }
            ? BlockType.HoldsFullFace(holderId, holderState)
            : BlockType.IsSolid(holderId);
}
