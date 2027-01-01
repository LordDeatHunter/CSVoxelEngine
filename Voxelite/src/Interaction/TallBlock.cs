using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free rules of a block two cells big: two tall (a door, <c>upperHalf</c> in its JSON), a lower half, which is the
/// block's item and what it drops, and an upper half in the cell right above it (<see cref="BlockType.UpperHalfId"/> /
/// <see cref="BlockType.LowerHalfId"/>); or two wide (a workbench, <c>sideHalf</c>), a main half and a side half in the
/// cell to the placing player's right, or two long (a sarcophagus, <c>sideHalfBehind</c>), the side half in the cell
/// behind the front, which the shared facing in the state byte names (<see cref="SideOffset"/>;
/// <see cref="BlockType.SideHalfId"/> / <see cref="BlockType.SideMainId"/>). Placement writes both with one state byte,
/// breaking either removes the other and drops the lower (main) half once (a blast or a support pop that clears one half
/// takes the other with it, <see cref="TryClearPartner"/>, and a half whose partner is gone drops nothing of its own,
/// <see cref="DropsWhenBroken"/>), and an openable pair (<see cref="DoorState"/>)
/// opens and shuts together: <c>Multiblock.Revert</c> in miniature. Shared by the placement, break and toggle paths in
/// <see cref="World"/> and the tests.
/// </summary>
public static class TallBlock
{
    /// <summary>
    /// The other half of the two-cell block <paramref name="id"/> at <paramref name="cell"/> in state
    /// <paramref name="state"/>: the cell above a lower half or below an upper one, beside a main or side half as its
    /// facing names, and the block that belongs there. False for every block that is not a half.
    /// </summary>
    public static bool TryGetPartner(ushort id, byte state, Vector3 cell, out Vector3 partnerCell, out ushort partnerId)
    {
        switch (BlockType.ById[id])
        {
            case { SideHalfId: not 0 } main:
                partnerCell = cell + SideOffset(state & 3, main.SideHalfBehind);
                partnerId = main.SideHalfId;
                return true;
            case { SideMainId: not 0 } side:
                partnerCell = cell - SideOffset(state & 3, side.SideHalfBehind);
                partnerId = side.SideMainId;
                return true;
            case { UpperHalfId: not 0 } lower:
                partnerCell = cell + Vector3.UnitY;
                partnerId = lower.UpperHalfId;
                return true;
            case { LowerHalfId: not 0 } upper:
                partnerCell = cell - Vector3.UnitY;
                partnerId = upper.LowerHalfId;
                return true;
            default:
                partnerCell = default;
                partnerId = 0;
                return false;
        }
    }

    /// <summary>
    /// Clears the other half of the half <paramref name="id"/> (state <paramref name="state"/>) just cleared from
    /// <paramref name="cell"/>, when it is still there, so a path that clears cells in a batch (a blast, its support pops)
    /// never leaves half a block behind whose later break would drop the block again. The block's one drop is the
    /// caller's, of <see cref="LowerOf"/> with that state. A raw clear (saved and journaled to every client); the caller
    /// remeshes <paramref name="partnerCell"/>'s chunk and runs the edit hooks around it. False when there is no partner.
    /// </summary>
    public static bool TryClearPartner(ChunkManager chunks, ushort id, byte state, Vector3 cell, out Vector3 partnerCell)
    {
        if (!TryGetPartner(id, state, cell, out partnerCell, out var partnerId)) return false;
        int x = (int)partnerCell.X, y = (int)partnerCell.Y, z = (int)partnerCell.Z;
        if (!chunks.TryGetCell(x, y, z, out var there, out _) || there != partnerId) return false;
        if (chunks.ChunkAt(x, y, z)?.ClearBlockAt(partnerCell) != partnerId) return false;
        chunks.UnmarkPlayerPlaced(x, y, z);
        return true;
    }

    /// <summary>
    /// Whether breaking the half <paramref name="id"/> drops the block: always for a lower (main) half, and for an upper
    /// (side) half only while its partner <paramref name="partnerPresent"/> stands. A half left alone by a save from before
    /// <see cref="TryClearPartner"/> already gave its block back when the lower half went.
    /// </summary>
    public static bool DropsWhenBroken(ushort id, bool partnerPresent) => partnerPresent || LowerOf(id) == id;

    /// <summary>The block a half drops and is picked as: the lower (main) half, for either half.</summary>
    public static ushort LowerOf(ushort id) => BlockType.ById[id] switch
    {
        { LowerHalfId: not 0 } upper => upper.LowerHalfId,
        { SideMainId: not 0 } side => side.SideMainId,
        _ => id,
    };

    /// <summary>
    /// From a wide block's main half to its side half, for the facing <paramref name="facing"/> (the front's normal: north,
    /// south, west, east) of a block that faces the player who placed it: one cell to that player's right, or, for a block
    /// that lies along its facing (<paramref name="behind"/>, <see cref="BlockType.SideHalfBehind"/>: a sarcophagus), one
    /// cell behind the front, away from that player.
    /// </summary>
    public static Vector3 SideOffset(int facing, bool behind = false) => (facing, behind) switch
    {
        (0, false) => -Vector3.UnitX,
        (1, false) => Vector3.UnitX,
        (2, false) => Vector3.UnitZ,
        (_, false) => -Vector3.UnitZ,
        (0, true) => Vector3.UnitZ,
        (1, true) => -Vector3.UnitZ,
        (2, true) => Vector3.UnitX,
        (_, true) => -Vector3.UnitX,
    };
}
