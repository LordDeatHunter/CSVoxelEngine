namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A shallow pit a puzzle digs under the floor of its room (<see cref="GardenRoomSketch.Dig"/>): two open rows, so a body
/// stands under a floor that still lies over them, and two locked cells of wall and bottom like any space of the dungeon.
/// What lies in it, and what covers it, is the furniture's (<see cref="GardenFurniture"/>). It is no
/// <see cref="GardenSpace"/>: it belongs to the room over it.
/// </summary>
/// <param name="Box">The open inside, in the garden's frame.</param>
/// <param name="FloorY">The world row of its bottom's cells.</param>
public sealed record GardenPit(GardenBox Box, int FloorY)
{
    /// <summary>The open rows between the bottom and the room's floor over it.</summary>
    internal const int Rows = 2;

    /// <summary>The row of the room's floor, whose cells cover the pit.</summary>
    public int LidY => FloorY + Rows + 1;

    /// <summary>The pit under <paramref name="box"/> of a room whose floor's cells are the row
    /// <paramref name="roomFloorY"/>.</summary>
    internal static GardenPit Under(GardenBox box, int roomFloorY) => new(box, roomFloorY - Rows - 1);

    /// <summary>Whether the open inside holds the cell.</summary>
    public bool Holds(int u, int y, int v) => y > FloorY && y < LidY && Box.Holds(u, v);

    /// <summary>Whether the cell is in the pit or in the floor over it, where a hole may open.</summary>
    public bool HoldsOrCovers(int u, int y, int v) => y > FloorY && y <= LidY && Box.Holds(u, v);

    /// <summary>Whether the pit or the shell round it, up to the room's floor, holds the cell.</summary>
    public bool ShellHolds(int u, int y, int v) =>
        y >= FloorY - (GardenConfig.ShellBlocks - 1) && y < LidY && Box.Grown(GardenConfig.ShellBlocks).Holds(u, v);
}
