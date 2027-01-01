using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>One mouthful of venom due now: the manager lobs it from the worm's lips.</summary>
/// <param name="Spot">The point it is meant for.</param>
/// <param name="Seconds">How long it is in the air.</param>
/// <param name="Burst">Whether it is a glob of the long lob, which bursts where it lands, rather than a gob of the
/// stream.</param>
public readonly record struct VenomShot(Vector3 Spot, float Seconds, bool Burst);
