namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// One column of a site's paving: <see cref="Y"/> is the block walked on, <see cref="Paving"/> its cell
/// (<see cref="Content.Structures.StructureCell.None"/> leaves the turf that is there), and <see cref="Step"/> the stair
/// standing on it where the path climbs, or none.
/// </summary>
internal readonly record struct SkyHomePath(int Y, int Paving, int Step);
