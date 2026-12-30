using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Barrels;

/// <summary>One liquid in a barrel (<see cref="BarrelContents.Liquids"/>).</summary>
/// <param name="Liquid">Which liquid.</param>
/// <param name="Ml">How many milliliters of it.</param>
public readonly record struct BarrelFill(BarrelLiquid Liquid, int Ml);
