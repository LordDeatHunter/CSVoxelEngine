using System.Numerics;
using System.Runtime.CompilerServices;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Where each face direction's bucket of a chunk's solid part ends (<see cref="ShadowCasterMesh"/>'s <c>solid</c>, the
/// head of its opaque list): the greedy pass emits the solid caster faces one face direction after the other in
/// <see cref="Chunk.CubeFaces"/> order, so bucket <c>f</c> runs from the previous bucket's end (0 for the first) to
/// element <c>f</c>. All zero when the build made no solid part, so every bucket is empty.
/// </summary>
[InlineArray(Count)]
public struct FaceBucketEnds
{
    /// <summary>One bucket per face direction.</summary>
    public const int Count = 6;

    private int _end;

    /// <summary>
    /// Whether any face of direction <paramref name="face"/> in the chunk whose box starts at
    /// <paramref name="chunkMin"/> can face an eye at <paramref name="eye"/>. A cube face on a +axis side lies on a plane
    /// one to <see cref="Chunk.Size"/> blocks past the box's minimum along that axis and looks toward +axis, so it faces
    /// away from (or edge-on to) every eye at or below the minimum; a -axis face mirrors that at the maximum. A pass
    /// whose eye a face turns away from draws no pixel of it: the camera culls it, and on the closed surface of the
    /// solid faces a face turned away always lies behind one turned toward the eye.
    /// </summary>
    public static bool MayFace(int face, Vector3 eye, Vector3 chunkMin) =>
        MayFace(face, eye, chunkMin, chunkMin + new Vector3(Chunk.Size));

    /// <summary><see cref="MayFace(int, Vector3, Vector3)"/> for faces anywhere in the box <paramref name="boxMin"/> to
    /// <paramref name="boxMax"/>.</summary>
    public static bool MayFace(int face, Vector3 eye, Vector3 boxMin, Vector3 boxMax)
    {
        var axis = ChunkMesher.FaceAxis[face];
        var e = axis switch { 0 => eye.X, 1 => eye.Y, _ => eye.Z };
        return ChunkMesher.FacePositive[face]
            ? e > axis switch { 0 => boxMin.X, 1 => boxMin.Y, _ => boxMin.Z }
            : e < axis switch { 0 => boxMax.X, 1 => boxMax.Y, _ => boxMax.Z };
    }
}
