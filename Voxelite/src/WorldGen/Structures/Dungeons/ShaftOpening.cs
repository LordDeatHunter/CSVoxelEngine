using VoxelEngine.Content.Dungeons;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// Where a shaft-reached dungeon (<see cref="ShaftAccess"/>) opens: its shaft column (<see cref="X"/>, <see cref="Z"/>) over
/// the entry room, the ground there at <see cref="GroundY"/> with the entrance stood on it turned <see cref="EntranceTurns"/>,
/// and the rope's lowest cell <see cref="RopeBottomY"/> in the room under it. Immutable.
/// </summary>
public sealed record ShaftOpening(ShaftAccess Access, int X, int Z, int GroundY, int EntranceTurns, int RopeBottomY)
{
    /// <summary>The world row of the entrance's layer 0: its ground layer stands one row over the ground.</summary>
    public int EntranceY => GroundY + 1 - Access.Entrance.GroundLayer;

    /// <summary>The entrance's anchor row, the solid cell the rope hangs from.</summary>
    public int AnchorY => EntranceY + Access.Anchor;

    /// <summary>The entrance's top row.</summary>
    public int TopY => EntranceY + Access.Entrance.Height - 1;
}
