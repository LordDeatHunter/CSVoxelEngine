namespace VoxelEngine.Simulation.Drying;

/// <summary>What hangs on one peg of a drying rack.</summary>
/// <param name="InputId">The item that was hung up, 0 for a bare peg. It stays the input once dry: the seconds say which.</param>
/// <param name="Seconds">How long it has hung in dry air since it started.</param>
/// <param name="Catalyst">How much of its recipe's catalyst was rubbed into it; it starts at the recipe's full amount.</param>
public readonly record struct RackPeg(ushort InputId, float Seconds, byte Catalyst = 0);
