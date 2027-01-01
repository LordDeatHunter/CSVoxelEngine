namespace VoxelEngine.WorldGen.Structures.Rooms;

/// <summary>An opened door of a <see cref="RoomLayout"/>: rooms <see cref="A"/> and <see cref="B"/> (indices into
/// <see cref="RoomLayout.Rooms"/>, on one floor) meet at wall cell (<see cref="X"/>, <see cref="Z"/>), a door of each.</summary>
public readonly record struct RoomLink(int A, int B, int X, int Z);
