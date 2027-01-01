using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Rooms;

/// <summary>
/// What a <see cref="RoomLayout"/> may grow to: <see cref="Floors"/> floors (fewer when a floor finds no room over the
/// stairs below), at most <see cref="MaxRooms"/>[floor] rooms on each (the last entry repeats for higher floors), every cell
/// within <see cref="MaxExtent"/> columns of the layout's origin on both axes (so the footprint is at most
/// <c>2 * MaxExtent + 1</c> wide), and <see cref="Attempts"/> placement tries per floor. <see cref="FirstRoom"/>, when
/// given, is the ground floor's first room (a dungeon's heart) instead of a weighted pick.
/// </summary>
public sealed record RoomLayoutOptions(int Floors, int[] MaxRooms, int MaxExtent, int Attempts = 48,
    StructureTemplate? FirstRoom = null);
