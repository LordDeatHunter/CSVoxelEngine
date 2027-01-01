namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// One space of a garden's dungeon: a hub, a hall, a room, a stair's shaft, the boss hall. Its <see cref="Box"/> is the
/// open inside; two locked cells of wall, floor and ceiling lie round it. The floor's cells are the row
/// <see cref="FloorY"/>, a body stands on the one over it, and the highest open row is <see cref="CeilingY"/>. What
/// furnishes a room reads <see cref="Purpose"/>, <see cref="FreeArea"/> and the layout's doorways
/// (<see cref="GardenLayout.LinksOf"/>).
/// </summary>
public sealed class GardenSpace
{
    /// <summary>The space's place in <see cref="GardenLayout.Spaces"/>.</summary>
    public required int Index { get; init; }

    /// <summary>1 the ground floor, 2 the one under it, 3 the boss's. A stair counts to the floor it leaves.</summary>
    public required int Floor { get; init; }

    public required GardenSpaceKind Kind { get; init; }

    /// <summary>The open inside, in the garden's own frame.</summary>
    public required GardenBox Box { get; init; }

    /// <summary>The world row of the floor's cells.</summary>
    public required int FloorY { get; init; }

    /// <summary>The open rows over the floor.</summary>
    public required int Height { get; init; }

    /// <summary>What the room is for; <see cref="GardenRoomPurpose.None"/> for anything but a room.</summary>
    public GardenRoomPurpose Purpose { get; internal set; }

    /// <summary>Whether finishing the room hands out a small key. A <see cref="GardenRoomPurpose.Key"/> or
    /// <see cref="GardenRoomPurpose.Falls"/> room always does, a puzzle or a fight now and then. A floor has as many of
    /// these rooms as key gates.</summary>
    public bool GivesKey { get; internal set; }

    /// <summary>The highest open row.</summary>
    public int CeilingY => FloorY + Height;

    /// <summary>The climb room: far taller than the others, always a puzzle.</summary>
    public bool IsTall => Kind == GardenSpaceKind.Room && Height >= GardenLayoutBuilder.TallRows;

    /// <summary>Whether a <see cref="Puzzles.IGardenPuzzle"/> furnishes the room: a puzzle's, or the waterfall that hides a
    /// key. Its floor stays clear of mounds, rocks and plants.</summary>
    public bool HoldsPuzzle => Purpose is GardenRoomPurpose.Puzzle or GardenRoomPurpose.Falls;

    /// <summary>The floor a room's furniture may stand on: the inside less the columns along the walls, where the wall
    /// bulges, the torches and the plants are.</summary>
    public GardenBox FreeArea => Box.Grown(-2);

    /// <summary>Whether building is refused here until the garden is conquered: a room of the dungeon, where a hub, a hall
    /// or a stair allows it.</summary>
    public bool RefusesBuilding => Kind is GardenSpaceKind.Room or GardenSpaceKind.BossHall or GardenSpaceKind.Treasury;

    /// <summary>Whether the open inside holds local (<paramref name="u"/>, <paramref name="v"/>) at world row
    /// <paramref name="y"/>.</summary>
    public bool Holds(int u, int y, int v) => y > FloorY && y <= CeilingY && Box.Holds(u, v);

    /// <summary>Whether the space or the shell round it holds the cell.</summary>
    public bool ShellHolds(int u, int y, int v) =>
        y >= FloorY - (GardenConfig.ShellBlocks - 1) && y <= CeilingY + GardenConfig.ShellBlocks
        && Box.Grown(GardenConfig.ShellBlocks).Holds(u, v);
}
