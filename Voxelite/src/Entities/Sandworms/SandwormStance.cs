using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>What the body is shaped by (<see cref="SandwormPosture"/>), all of it known to a client's mirror.</summary>
/// <param name="Phase">The worm's phase.</param>
/// <param name="Seconds">How long it has been in it.</param>
/// <param name="Facing">The head's yaw.</param>
/// <param name="Point">The ground point its set piece is laid out from; a standing worm's root.</param>
internal readonly record struct SandwormStance(SandwormPhase Phase, float Seconds, float Facing, Vector3 Point);
