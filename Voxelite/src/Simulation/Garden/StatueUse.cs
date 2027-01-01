using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Garden;

/// <summary>A player's right-click on a statue, after it did what it does (<see cref="GardenStatues.Used"/>).</summary>
/// <param name="Statue">The statue.</param>
/// <param name="Player">Who used it.</param>
/// <param name="ItemId">The item it was given, 0 when it was only touched or its gift taken back.</param>
public readonly record struct StatueUse(GardenStatue Statue, PlayerContext Player, ushort ItemId);
