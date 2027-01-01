namespace VoxelEngine.WorldGen.Shrines;

/// <summary>A cell on a nest's floor something waits in: a spider, one of its young or a centipede.</summary>
public readonly record struct ShrineLair(int X, int Y, int Z, ShrineBeast Beast);
