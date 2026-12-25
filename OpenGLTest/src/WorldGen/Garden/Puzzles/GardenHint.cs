namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A mural that helps with a puzzle somewhere else on the same floor.
/// </summary>
/// <param name="For">The room of the puzzle it belongs to.</param>
/// <param name="Space">The space it is found in; for one in a nook the room before it.</param>
/// <param name="Nook">The nook whose back wall it is on, or -1.</param>
/// <param name="Panel">The mural itself.</param>
/// <param name="Covered">Whether a curtain of vines hangs over it, to be cut or looked behind.</param>
public sealed record GardenHint(int For, int Space, int Nook, GardenPanel Panel, bool Covered);
