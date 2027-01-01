using System.Numerics;

namespace VoxelEngine.Interaction.Planning;

/// <summary>One cell a placement writes: the block and the state byte it goes in with.</summary>
public readonly record struct PlannedCell(Vector3 Cell, ushort Id, byte State);
