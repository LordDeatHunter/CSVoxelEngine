namespace VoxelEngine.Simulation.Drying;

/// <summary>What a right-click on a drying rack did to the hand.</summary>
/// <param name="Consume">Whether one of the held item was hung up.</param>
/// <param name="GiveId">What came off the rack, 0 for nothing.</param>
/// <param name="GiveCount">How many of <paramref name="GiveId"/>.</param>
public readonly record struct RackUse(bool Consume, ushort GiveId = 0, int GiveCount = 0);
