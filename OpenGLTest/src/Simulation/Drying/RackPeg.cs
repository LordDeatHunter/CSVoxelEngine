namespace VoxelEngine.Simulation.Drying;

/// <summary>What hangs on one peg of a drying rack.</summary>
/// <param name="InputId">The item that was hung up, 0 for a bare peg. It stays the input once dry: the seconds say which.</param>
/// <param name="Seconds">How long it has hung in dry air.</param>
public readonly record struct RackPeg(ushort InputId, float Seconds);
