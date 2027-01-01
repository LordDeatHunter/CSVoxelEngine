namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The water in one tile of the root channels at a moment (<see cref="ChannelFlow"/>), and how the tile lies.</summary>
/// <param name="Fill">How far through its groove the water has run: 0 dry, 1 out of every opening.</param>
/// <param name="Level">How high it stands: 0 dry, 1 the full depth.</param>
/// <param name="Entry">The side of the grid it came in by.</param>
/// <param name="Offset">The quarter turns the tile still lies off its turn, less than none while it turns clockwise.</param>
internal readonly record struct ChannelTileFlow(float Fill, float Level, int Entry, float Offset);
