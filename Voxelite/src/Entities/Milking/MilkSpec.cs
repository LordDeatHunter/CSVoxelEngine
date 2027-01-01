using System.Numerics;

namespace VoxelEngine.Entities.Milking;

/// <summary>
/// What a kind gives when it is milked (the entity file's <c>milk</c>): the cold liquid <see cref="MaterialId"/>, how much
/// of it one animal holds at most, how much of that comes back a second, how fast it runs while it is milked, and where
/// its teats are in the unanimated model, in blocks from the middle of its feet (+X its right, -Z its front). GL-free.
/// </summary>
public sealed record MilkSpec(byte MaterialId, int CapacityMl, float RefillMlPerSecond, float FlowMlPerSecond, Vector3 Udder);
