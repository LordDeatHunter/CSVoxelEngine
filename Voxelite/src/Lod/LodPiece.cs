using System.Numerics;

namespace VoxelEngine.Lod;

/// <summary>
/// One height slab of a far-LOD region's opaque mesh in one direction, the least a pass draws or skips: which cube face it
/// holds, which slab it belongs to and that slab's box in world blocks.
/// </summary>
internal readonly record struct LodPiece(byte Face, int Slab, Vector3 Min, Vector3 Max);
