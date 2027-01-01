namespace VoxelEngine.Simulation.Barrels;

/// <summary>One kind of item in a barrel (<see cref="BarrelContents.Items"/>).</summary>
/// <param name="Id">The item.</param>
/// <param name="Count">How many of it.</param>
public readonly record struct BarrelStack(ushort Id, int Count);
