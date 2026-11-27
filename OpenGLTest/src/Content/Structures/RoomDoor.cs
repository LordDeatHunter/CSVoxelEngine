namespace VoxelEngine.Content.Structures;

/// <summary>One door of a room template: its cell on the wall line, in the template's footprint coordinates, and the wall it
/// lies on.</summary>
public readonly record struct RoomDoor(int X, int Z, RoomSide Side);
