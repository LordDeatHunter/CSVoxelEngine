using System;
using System.Numerics;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Where the parts of a chunk's opaque index list lie (<see cref="ShadowCasterMesh.Compose"/>'s
/// <c>[solid | moved | rest | fins | spread | casters]</c>) and which index runs each chunk pass draws of it, with the chunk's
/// leaf fringe fins and turf overlays (<see cref="GrassSpread"/>) shown or not (<see cref="FringeDistance"/>). With no fins part (<see cref="FinCount"/> 0) every
/// pass draws what it drew before the part existed. The camera and the mirror also leave out the solid part's face
/// buckets that cannot face their eye (<see cref="FaceBucketEnds.MayFace"/>), so a chunk off to one side of the eye on
/// an axis spares the vertex stage that axis's far-side faces.
/// </summary>
/// <param name="Total">Every index of the list.</param>
/// <param name="CameraCount">The camera range's length from index 0: everything before the caster quads.</param>
/// <param name="CasterFirst">First index of the shadow range, which runs to the end.</param>
/// <param name="FinFirst">First index of the fins part; where the spread starts when there is none.</param>
/// <param name="FinCount">The fins part's length, both windings; the spread follows it.</param>
/// <param name="SpreadCount">The turf overlays' length; they end at <paramref name="CameraCount"/>.</param>
/// <param name="SolidEnds">The solid part's face buckets, from index 0.</param>
public readonly record struct ChunkIndexRanges(int Total, int CameraCount, int CasterFirst, int FinFirst, int FinCount,
    int SpreadCount, FaceBucketEnds SolidEnds)
{
    /// <summary>The most runs <see cref="FacingRuns"/> returns: six buckets and the rest, every second one skipped.</summary>
    public const int MaxFacingRuns = 4;

    /// <summary>The ranges of a built mesh.</summary>
    public static ChunkIndexRanges Of(ChunkMeshData mesh)
    {
        var camera = mesh.Indices.Count - mesh.CasterIndexCount;
        return mesh.FinIndexCount > 0
            ? new(mesh.Indices.Count, camera, mesh.CasterIndexStart, mesh.FinIndexStart, mesh.FinIndexCount,
                mesh.SpreadIndexCount, mesh.SolidFaceEnds)
            : new(mesh.Indices.Count, camera, mesh.CasterIndexStart, camera - mesh.SpreadIndexCount, 0,
                mesh.SpreadIndexCount, mesh.SolidFaceEnds);
    }

    /// <summary>The camera's range from index 0 (back faces culled, so of each fin's two windings only the one facing
    /// the eye draws): every quad, every quad but the turf overlays, or without the <paramref name="fins"/> neither.</summary>
    public int CameraIndexCount(bool fins, bool spread) =>
        !fins ? FinFirst : spread ? CameraCount : CameraCount - SpreadCount;

    /// <summary>The mirror's range from index 0. It culls no faces, so each fin's second winding would only redraw the
    /// first's fragments at the same depth: the range stops after the first windings, or before the fins. It never
    /// reaches the turf overlays: they lie on tops, which no reflected ray in level water meets from above.</summary>
    public int MirrorIndexCount(bool fins) => fins ? FinFirst + FinCount / 2 : FinFirst;

    /// <summary>
    /// The index runs a pass draws of the range <c>[0, <paramref name="end"/>)</c> (<see cref="CameraIndexCount"/> or
    /// <see cref="MirrorIndexCount"/>) for an eye at <paramref name="eye"/>: the solid part's face buckets that may face
    /// it (<see cref="FaceBucketEnds.MayFace"/>), then everything after the solid part, adjacent ones joined. Writes each
    /// run's first index and length and returns how many there are (at most <see cref="MaxFacingRuns"/>).
    /// </summary>
    public int FacingRuns(int end, Vector3 eye, Vector3 chunkMin, Span<int> firsts, Span<int> counts)
    {
        var runs = new Runs(firsts, counts);
        var start = 0;
        for (var face = 0; face < FaceBucketEnds.Count; face++)
        {
            runs.Add(start, SolidEnds[face], FaceBucketEnds.MayFace(face, eye, chunkMin));
            start = SolidEnds[face];
        }
        // Everything after the solid part draws (its own back faces are the rasterizer's to cull)
        runs.Add(start, end, true);
        return runs.Finish();
    }

    /// <summary>The shadow cascades' ranges: the rest up to the fins, then the fins' second windings (when shown) and
    /// the caster quads. The turf overlays between those two may go along: on a solid top they write no new depth.
    /// Returns how many ranges there are (1 when the two meet, as with no fins part).</summary>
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

    // Collects index runs in order: a drawn segment that starts where the open run ends extends it, so a skipped
    // segment between two drawn ones splits them
    private ref struct Runs(Span<int> firsts, Span<int> counts)
    {
        private readonly Span<int> _firsts = firsts;
        private readonly Span<int> _counts = counts;
        private int _start = -1;
        private int _end;
        private int _count;

        public void Add(int start, int end, bool draw)
        {
            if (!draw || end <= start) return;
            if (_start >= 0 && _end == start)
            {
                _end = end;
                return;
            }
            Close();
            _start = start;
            _end = end;
        }

        // Closes the open run and returns how many there are
        public int Finish()
        {
            Close();
            return _count;
        }

        private void Close()
        {
            if (_start < 0) return;
            _firsts[_count] = _start;
            _counts[_count++] = _end - _start;
            _start = -1;
        }
    }
}
