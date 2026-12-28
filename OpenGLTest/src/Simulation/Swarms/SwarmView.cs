using System.Numerics;

namespace VoxelEngine.Simulation.Swarms;

/// <summary>
/// One swarm as everyone sees it, and all of it that is sent: its insects are made up from it on each side
/// (<see cref="Particles.Swarms.SwarmFlock"/>).
/// </summary>
/// <param name="Id">Its own number while it lives.</param>
/// <param name="Count">How many insects are left.</param>
/// <param name="Position">Its middle; while it feeds, the middle of its prey.</param>
/// <param name="Radius">Half the width of what it is all over, in blocks (0 while it has no prey).</param>
/// <param name="HalfHeight">Half the height of the same.</param>
public readonly record struct SwarmView(int Id, SwarmKind Kind, SwarmPhase Phase, int Count, Vector3 Position, Vector3 Velocity,
    float Radius, float HalfHeight);
