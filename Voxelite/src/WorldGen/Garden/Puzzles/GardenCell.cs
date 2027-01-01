namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>A cell in a garden's own frame: a local column (<see cref="GardenSite.ToWorld"/>) and a world row.</summary>
public readonly record struct GardenCell(int U, int Y, int V);
