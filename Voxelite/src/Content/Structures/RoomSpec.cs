using System.Collections.Generic;

namespace VoxelEngine.Content.Structures;

/// <summary>
/// What makes a <see cref="StructureKind.Room"/> template a room: the set it belongs to, its door cells on the wall line, the
/// size of the opening a door makes and the stair hole cells that open its ceiling to the floor above (empty for a room
/// without stairs), each precomputed for the template's four clockwise quarter turns with the same (x, z) to
/// (size - 1 - z, x) map the cells turn by. Layer 0 is the room's floor and its top layer its ceiling; a door opens
/// <see cref="DoorHeight"/> cells over the floor and <see cref="DoorWidth"/> wall cells centered on its own.
/// </summary>
public sealed class RoomSpec
{
    private readonly RoomDoor[][] _doors = new RoomDoor[4][];
    private readonly (int X, int Z)[][] _stairs = new (int X, int Z)[4][];

    internal RoomSpec(string set, int size, IReadOnlyList<(int X, int Z)> doors, int doorWidth, int doorHeight,
        IReadOnlyList<(int X, int Z)> stairs)
    {
        Set = set;
        DoorWidth = doorWidth;
        DoorHeight = doorHeight;
        var doorCells = new List<(int X, int Z)>(doors);
        var stairCells = new List<(int X, int Z)>(stairs);
        for (var t = 0; t < 4; t++)
        {
            _doors[t] = new RoomDoor[doorCells.Count];
            for (var i = 0; i < doorCells.Count; i++)
                _doors[t][i] = new RoomDoor(doorCells[i].X, doorCells[i].Z, SideOf(doorCells[i].X, doorCells[i].Z, size));
            _stairs[t] = stairCells.ToArray();
            Turn(doorCells, size);
            Turn(stairCells, size);
        }
    }

    /// <summary>The room set it belongs to; a layout joins rooms of one set only.</summary>
    public string Set { get; }

    /// <summary>How many wall cells a door opens, centered on its door cell (odd); shared by every room of the set.</summary>
    public int DoorWidth { get; }

    /// <summary>How many cells over the floor a door opens; shared by every room of the set.</summary>
    public int DoorHeight { get; }

    /// <summary>The door cells after <paramref name="turns"/> clockwise quarter turns.</summary>
    public IReadOnlyList<RoomDoor> Doors(int turns) => _doors[turns & 3];

    /// <summary>The stair hole cells after <paramref name="turns"/> clockwise quarter turns: inner cells whose ceiling opens
    /// to a room above, the first one the cell a higher floor starts over. Empty for a room without stairs.</summary>
    public IReadOnlyList<(int X, int Z)> Stairs(int turns) => _stairs[turns & 3];

    /// <summary>The wall a cell on the footprint's edge (never a corner) lies on.</summary>
    internal static RoomSide SideOf(int x, int z, int size) =>
        z == 0 ? RoomSide.North : z == size - 1 ? RoomSide.South : x == 0 ? RoomSide.West : RoomSide.East;

    private static void Turn(List<(int X, int Z)> cells, int size)
    {
        for (var i = 0; i < cells.Count; i++) cells[i] = (size - 1 - cells[i].Z, cells[i].X);
    }
}
