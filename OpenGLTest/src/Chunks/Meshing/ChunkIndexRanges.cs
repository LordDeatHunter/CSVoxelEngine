namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Where the parts of a chunk's opaque index list lie (<see cref="ShadowCasterMesh.Compose"/>'s
/// <c>[solid | moved | rest | fins | casters]</c>) and which index ranges each chunk pass draws of it, with the chunk's
/// leaf fringe fins shown or not (<see cref="FringeDistance"/>). With no fins part (<see cref="FinCount"/> 0) every
/// pass draws what it drew before the part existed.
/// </summary>
/// <param name="Total">Every index of the list.</param>
/// <param name="CameraCount">The camera range's length from index 0: everything before the caster quads.</param>
/// <param name="CasterFirst">First index of the shadow range, which runs to the end.</param>
/// <param name="FinFirst">First index of the fins part; <paramref name="CameraCount"/> when there is none.</param>
/// <param name="FinCount">The fins part's length, both windings; it ends at <paramref name="CameraCount"/>.</param>
public readonly record struct ChunkIndexRanges(int Total, int CameraCount, int CasterFirst, int FinFirst, int FinCount)
{
    /// <summary>The ranges of a built mesh.</summary>
    public static ChunkIndexRanges Of(ChunkMeshData mesh)
    {
        var camera = mesh.Indices.Count - mesh.CasterIndexCount;
        return mesh.FinIndexCount > 0
            ? new(mesh.Indices.Count, camera, mesh.CasterIndexStart, mesh.FinIndexStart, mesh.FinIndexCount)
            : new(mesh.Indices.Count, camera, mesh.CasterIndexStart, camera, 0);
    }

    /// <summary>The camera's range from index 0 (back faces culled, so of each fin's two windings only the one facing
    /// the eye draws): every quad, or every quad but the fins.</summary>
    public int CameraIndexCount(bool fins) => fins ? CameraCount : FinFirst;

    /// <summary>The mirror's range from index 0. It culls no faces, so each fin's second winding would only redraw the
    /// first's fragments at the same depth: the range stops after the first windings, or before the fins.</summary>
    public int MirrorIndexCount(bool fins) => fins ? FinFirst + FinCount / 2 : FinFirst;

    /// <summary>The shadow cascades' ranges: the rest up to the fins, then the fins' second windings (when shown) and
    /// the caster quads. Returns how many ranges there are (1 when the two meet, as with no fins part).</summary>
    public int ShadowRanges(bool fins, out int firstA, out int countA, out int firstB, out int countB)
    {
        firstA = CasterFirst;
        firstB = fins ? FinFirst + FinCount / 2 : CameraCount;
        countB = Total - firstB;
        if (firstB == FinFirst)
        {
            countA = Total - CasterFirst;
            return 1;
        }
        countA = FinFirst - CasterFirst;
        return 2;
    }
}
