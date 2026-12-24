namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// One change of the burning set, as the server journals it for its clients and a mirror applies it: the cell, and
/// either what burns there now (<see cref="Cell"/> set) or why it stopped (<see cref="End"/>).
/// </summary>
public readonly record struct FireChange(int X, int Y, int Z, BurningCell? Cell, FireEnd End);
