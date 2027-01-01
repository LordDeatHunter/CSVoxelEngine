namespace VoxelEngine.Content.Dungeons;

/// <summary>
/// A tunnel lined with <see cref="Lining"/> and framed by <see cref="Beam"/>s, run from the entry room's wall at its floor
/// level out to where the ground falls to its floor within <see cref="MaxLength"/> cells, its passage
/// <see cref="HalfWidth"/> cells either side of its axis and <see cref="Height"/> cells high, climbing one row every two cells
/// over a <see cref="Step"/> half block when one is named, a <see cref="Door"/> (and its <see cref="DoorUpper"/> half) at its
/// mouth. Immutable.
/// </summary>
public sealed record AditAccess(int MaxLength, ushort Lining, ushort Beam, ushort Step, ushort Door, ushort DoorUpper,
    int HalfWidth, int Height) : DungeonAccess
{
    /// <summary>The tunnel, its side wall and a column of slack.</summary>
    public override int Reach => MaxLength + 2;

    /// <summary>Whether its tunnels climb toward the surface.</summary>
    public bool Climbs => Step != BlockType.Air;
}
