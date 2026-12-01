namespace VoxelEngine.Content.Dungeons;

/// <summary>
/// A tunnel lined with <see cref="Lining"/> and framed by <see cref="Beam"/>s, run from the entry room's wall at its floor
/// level out to where the ground falls to its floor within <see cref="MaxLength"/> cells, climbing one row every two cells
/// over a <see cref="Step"/> half block when one is named, a <see cref="Door"/> (and its <see cref="DoorUpper"/> half) at its
/// mouth; when <see cref="BackExit"/> names a block, a second tunnel from the room farthest from the entry, its mouth hidden
/// by that block. Immutable.
/// </summary>
public sealed record AditAccess(int MaxLength, ushort Lining, ushort Beam, ushort Step, ushort Door, ushort DoorUpper,
    ushort BackExit) : DungeonAccess
{
    /// <summary>The tunnel, its side wall and a column of slack.</summary>
    public override int Reach => MaxLength + 2;

    /// <summary>Whether its tunnels climb toward the surface.</summary>
    public bool Climbs => Step != BlockType.Air;

    /// <summary>Whether a hidden back exit is dug too.</summary>
    public bool HasBackExit => BackExit != BlockType.Air;
}
