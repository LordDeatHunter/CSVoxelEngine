using System.Collections.Generic;

namespace VoxelEngine.Simulation.Drying;

/// <summary>What a right-click on a drying rack did to the hand.</summary>
/// <param name="Consume">Whether one of the held item was hung up or rubbed in.</param>
/// <param name="Gives">What came off the rack, one id a piece.</param>
public readonly record struct RackUse(bool Consume, IReadOnlyList<ushort> Gives);
