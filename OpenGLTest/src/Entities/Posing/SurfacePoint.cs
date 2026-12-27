using System.Numerics;

namespace VoxelEngine.Entities.Posing;

/// <summary>A point on the skin of a posed rig (<see cref="RigSurface"/>).</summary>
/// <param name="Part">The part it is on, an index into <see cref="RigSkeleton.Names"/>.</param>
/// <param name="At">Where it is in the world.</param>
/// <param name="Normal">The way its face looks, a unit vector.</param>
/// <param name="Linear">The linear color its skin has there.</param>
internal readonly record struct SurfacePoint(int Part, Vector3 At, Vector3 Normal, Vector3 Linear);
