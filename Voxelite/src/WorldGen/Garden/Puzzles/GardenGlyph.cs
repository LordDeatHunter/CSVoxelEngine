namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>One icon of a picture, over <paramref name="Pips"/> dots that number it (0 for none).</summary>
public readonly record struct GardenGlyph(GardenIcon Icon, int Pips = 0);
