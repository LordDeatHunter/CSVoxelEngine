using Voxelite.Content.Stations;

namespace Voxelite.Interaction.Upgrades;

/// <summary>A tool on a station in a crafter's reach: the station's main cell, the upgrade the tool is there, and the
/// crafts it has left (<see cref="int.MaxValue"/> for one that never wears).</summary>
public readonly record struct NearStationTool((int X, int Y, int Z) Cell, StationUpgrade Upgrade, int UsesLeft);
