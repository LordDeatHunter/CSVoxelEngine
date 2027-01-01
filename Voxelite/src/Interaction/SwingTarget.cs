using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Interaction;

/// <summary>One mob a left click reaches (<see cref="Combat.GatherTargets"/>).</summary>
/// <param name="Distance">How far from the eye the point struck is, blocks.</param>
/// <param name="Mob">The mob.</param>
/// <param name="At">The point struck, one of the mob's <see cref="Mob.AimPoints"/>.</param>
internal readonly record struct SwingTarget(float Distance, Mob Mob, Vector3 At);
