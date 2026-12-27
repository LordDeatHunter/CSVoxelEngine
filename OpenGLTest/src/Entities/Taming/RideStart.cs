using System.Numerics;

namespace VoxelEngine.Entities.Taming;

/// <summary>Where a ride on a mount that never lands began: what a rider and a mount left over the open void go back to.</summary>
/// <param name="Center">The mount's body center then.</param>
/// <param name="Eye">The eye of the player who got on, still on their feet.</param>
public readonly record struct RideStart(Vector3 Center, Vector3 Eye);
