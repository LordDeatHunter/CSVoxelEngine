namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>What is remembered of one puzzle, in a save and on the wire alike: the garden's key, the room, the kind that lay
/// there when it was written and the puzzle's own bytes (<see cref="LivePuzzle.Capture"/>). One whose room now holds another
/// kind counts for nothing.</summary>
public sealed record GardenPuzzleState((int CellX, int CellZ, int Set) Garden, int Room, string Kind, byte[] State);
