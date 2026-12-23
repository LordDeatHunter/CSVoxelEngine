using System.Numerics;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>A sarcophagus with a mummy in it (<see cref="PyramidFeatures.Sarcophagi"/>): its room's index, where the
/// mummy's feet stand once it has risen, the yaw it faces, and whether it lies in the burial chamber (where only the
/// pharaoh's crook wakes it).</summary>
public readonly record struct PyramidSarcophagus(int Room, Vector3 Feet, float Facing, bool InChamber);
