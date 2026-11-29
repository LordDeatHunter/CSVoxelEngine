using System.Numerics;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free rules of a block two cells big: two tall (a door, <c>upperHalf</c> in its JSON), a lower half, which is the
/// block's item and what it drops, and an upper half in the cell right above it (<see cref="BlockType.UpperHalfId"/> /
/// <see cref="BlockType.LowerHalfId"/>); or two wide (a workbench, <c>sideHalf</c>), a main half and a side half in the
/// cell to the placing player's right, which the shared facing in the state byte names (<see cref="SideOffset"/>;
/// <see cref="BlockType.SideHalfId"/> / <see cref="BlockType.SideMainId"/>). Placement writes both with one state byte,
/// breaking either removes the other and drops the lower (main) half once, and an openable pair (<see cref="DoorState"/>)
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
                partnerCell = cell + SideOffset(state & 3);
                partnerId = main.SideHalfId;
                return true;
            case { SideMainId: not 0 } side:
                partnerCell = cell - SideOffset(state & 3);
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

    /// <summary>The block a half drops and is picked as: the lower (main) half, for either half.</summary>
    public static ushort LowerOf(ushort id) => BlockType.ById[id] switch
    {
        { LowerHalfId: not 0 } upper => upper.LowerHalfId,
        { SideMainId: not 0 } side => side.SideMainId,
        _ => id,
    };

    /// <summary>
    /// From a wide block's main half to its side half, for the facing <paramref name="facing"/> (the front's normal: north,
    /// south, west, east) of a block that faces the player who placed it: one cell to that player's right.
    /// </summary>
    public static Vector3 SideOffset(int facing) => facing switch
    {
        0 => -Vector3.UnitX,
        1 => Vector3.UnitX,
        2 => Vector3.UnitZ,
        _ => -Vector3.UnitZ,
    };
}
