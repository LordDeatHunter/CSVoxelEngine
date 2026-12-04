using System.Numerics;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// What a player's held rod shows, for the renderer: where its line ends (<see cref="Lure"/>, the cast lure's position,
/// or null while nothing is cast and the hook dangles under the tip), whether a fish pulls it taut (<see cref="Taut"/>)
/// and the bait on its hook (<see cref="Bait"/>, 0 for none; drawn at the dangling hook, or under the lure once cast).
/// </summary>
public readonly record struct AnglerLook(Vector3? Lure, bool Taut, ushort Bait);
