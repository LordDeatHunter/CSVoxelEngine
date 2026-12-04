using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Geometry;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Per-thread builder of a chunk's depth-only shadow caster mesh, filled by the greedy pass
/// (<see cref="ChunkMesher.EmitGreedyFaces"/>) and laid out by <see cref="Compose"/> as one opaque list
/// <c>[solid | rest | casters]</c>:
/// the visible quads of every solid caster face (<see cref="BlockType.SolidCasterFaces"/>) first, then every other
/// opaque quad, then this builder's merged quads. The camera and mirror draw the first two parts, the shadow
/// cascades the last two, so a caster face is drawn once in each and both are one contiguous index range.
/// A depth map sees none of what splits the visible greedy merge (texture, tint, AO, light), so the solid faces
/// of one face slice merge as a single bit plane into far fewer quads; their alpha test passes on every texel
/// (the tile is fully opaque), so the map is the same as the visible quads would write. The build never awaits,
/// so one instance per thread is safe, like <see cref="MeshScratch"/>.
/// </summary>
internal sealed class ShadowCasterMesh
{
    [ThreadStatic] private static ShadowCasterMesh? _current;

    /// <summary>This thread's builder, cleared for a new build.</summary>
    internal static ShadowCasterMesh Begin()
    {
        var current = _current ??= new ShadowCasterMesh();
        current.SolidVertices.Clear();
        current.SolidIndices.Clear();
        current.SolidIndexOffset = 0;
        current._casterVertices.Clear();
        current._casterIndices.Clear();
        return current;
    }

    /// <summary>The visible quads of the solid caster faces, indexed from 0; the greedy pass emits them here.</summary>
    internal readonly List<Vertex> SolidVertices = new();
    internal readonly List<ushort> SolidIndices = new();
    internal ushort SolidIndexOffset;

    // The merged depth-only quads, indexed from 0
    private readonly List<Vertex> _casterVertices = new();
    private readonly List<ushort> _casterIndices = new();

    /// <summary>The current face slice's solid caster faces: bit <c>col</c> of row <c>row</c>, in the greedy pass's
    /// row/col convention for the face's axis. <see cref="EmitSlice"/> consumes and clears it.</summary>
    internal readonly ushort[] Rows = new ushort[Size];

    /// <summary>
    /// Merges the slice's solid caster faces (<see cref="Rows"/>) into the widest, then tallest, rectangles and
    /// emits each as one quad on face <paramref name="f"/>'s plane at <paramref name="depth"/>, wound and placed
    /// exactly like <see cref="ChunkMesher.EmitGreedyRun"/>'s. Every vertex is plain: no sway, full alpha, UV 0
    /// on <see cref="BlockType.SolidCasterTile"/>, since the shadow program reads nothing else of a non-swaying one.
    /// </summary>
    internal void EmitSlice(int f, int axis, int depth)
    {
        var normal = CubeFaces[f].normal;
        var corners = CubeFaces[f].face;
        var layer = BlockType.SolidCasterTile;
        for (var row = 0; row < Size; row++)
        {
            var bits = (int)Rows[row];
            while (bits != 0)
            {
                var start = BitOperations.TrailingZeroCount(bits);
                var width = BitOperations.TrailingZeroCount(~(bits >> start));
                var mask = ((1 << width) - 1) << start;
                var height = 1;
                while (row + height < Size && (Rows[row + height] & mask) == mask)
                {
                    Rows[row + height] &= (ushort)~mask;
                    height++;
                }
                bits &= ~mask;

                Vector3 origin, extent;
                switch (axis)
                {
                    case 0:
                        origin = new Vector3(depth, row, start);
                        extent = new Vector3(1f, height, width);
                        break;
                    case 1:
                        origin = new Vector3(row, depth, start);
                        extent = new Vector3(height, 1f, width);
                        break;
                    default:
                        origin = new Vector3(start, row, depth);
                        extent = new Vector3(width, height, 1f);
                        break;
                }

                var offset = (ushort)_casterVertices.Count;
                for (var j = 0; j < 4; j++)
                    _casterVertices.Add(new Vertex(origin + corners[j] * extent, 255, 255, 255, 255, Vector2.Zero, layer,
                        normal: normal));
                _casterIndices.Add(offset);
                _casterIndices.Add((ushort)(offset + 1));
                _casterIndices.Add((ushort)(offset + 2));
                _casterIndices.Add(offset);
                _casterIndices.Add((ushort)(offset + 2));
                _casterIndices.Add((ushort)(offset + 3));
            }
            Rows[row] = 0;
        }
    }

    /// <summary>
    /// Lays the build out as <c>[solid | twins | rest | casters]</c> in pooled lists of the right size class, every
    /// part's indices rebased to its place. The rest is the build scratch pair
    /// <paramref name="restVertices"/>/<paramref name="restIndices"/>, which goes back to <paramref name="pool"/>;
    /// the twins are its quads whose next quad is the same quad wound the other way (a leaf fringe fin's or a cross
    /// plant's two sides, <see cref="ShadowTwins"/>): the depth pass draws both windings, so the second one alone
    /// writes the same depth, and the first moves into the visible-only part, still drawn before its twin.
    /// <paramref name="casterIndexStart"/> is where the shadow range starts and <paramref name="casterIndexCount"/>
    /// how many trailing indices only it draws. A chunk whose parts would pass the ushort index range drops the
    /// merged quads (the shadow range is then the whole mesh), and one whose visible parts alone pass it loses the
    /// overflowing quads at the tail, as the single-list build stops emitting into a full list.
    /// </summary>
    internal (List<Vertex> Vertices, List<ushort> Indices) Compose(MeshBufferPool pool,
        List<Vertex> restVertices, List<ushort> restIndices, out int casterIndexStart, out int casterIndexCount)
    {
        const int maxVertices = ushort.MaxValue + 1;
        var solidCount = SolidVertices.Count;
        var restCount = Math.Min(restVertices.Count, (maxVertices - solidCount) & ~3);
        var restIndexCount = restCount == restVertices.Count ? restIndices.Count : restCount / 4 * 6;
        var withCasters = solidCount + restCount + _casterVertices.Count <= maxVertices;
        var casterCount = withCasters ? _casterVertices.Count : 0;
        var casterIndices = withCasters ? _casterIndices.Count : 0;

        var rest = CollectionsMarshal.AsSpan(restVertices)[..restCount];
        var restIdx = CollectionsMarshal.AsSpan(restIndices)[..restIndexCount];
        var (vertices, indices) = pool.RentBuilt(solidCount + restCount + casterCount,
            SolidIndices.Count + restIndexCount + casterIndices);
        vertices.AddRange(CollectionsMarshal.AsSpan(SolidVertices));
        indices.AddRange(CollectionsMarshal.AsSpan(SolidIndices));

        // Only quads of four own vertices and six own indices can move; any other layout keeps the rest as it is
        var quads = restCount / 4;
        var moved = _moved;
        moved.Clear();
        if (withCasters && restIndexCount == quads * 6 && OwnQuads(restIdx))
        {
            for (var q = 0; q + 1 < quads; q++)
            {
                if (!ShadowTwins(rest, restIdx, q)) continue;
                moved.Add(q);
                q++;
            }
        }

        // The twins' first quads, then every other quad of the rest, each part in build order; with nothing to move
        // the rest goes over whole, whatever its layout
        var shadowStart = indices.Count + moved.Count * 6;
        if (moved.Count == 0)
        {
            vertices.AddRange(rest);
            AddRebased(indices, restIdx, solidCount);
        }
        else
        {
            foreach (var q in moved)
                AddQuad(vertices, indices, rest, restIdx, q);
            var next = 0;
            for (var q = 0; q < quads; q++)
            {
                if (next < moved.Count && moved[next] == q)
                {
                    next++;
                    continue;
                }
                AddQuad(vertices, indices, rest, restIdx, q);
            }
        }
        pool.ReturnBuildScratch(restVertices, restIndices);

        vertices.AddRange(CollectionsMarshal.AsSpan(_casterVertices)[..casterCount]);
        AddRebased(indices, CollectionsMarshal.AsSpan(_casterIndices)[..casterIndices], solidCount + restCount);

        casterIndexStart = withCasters ? shadowStart : 0;
        casterIndexCount = casterIndices;
        return (vertices, indices);
    }

    // The quads Compose moves out of the shadow range, ascending
    private readonly List<int> _moved = new();

    // Whether every quad q of the rest indexes only its own four vertices 4q..4q+3
    private static bool OwnQuads(ReadOnlySpan<ushort> indices)
    {
        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] >> 2 != i / 6) return false;
        }
        return true;
    }

    /// <summary>
    /// Whether quad <paramref name="q"/> + 1 is quad <paramref name="q"/> wound the other way, as the depth-only
    /// shadow program sees it: corners 0, 3, 2, 1 of one are corners 0, 1, 2, 3 of the other in position, UV, slice
    /// and sway (the sway weight too when it sways), and both split along the 0-2 diagonal, so the two cover the
    /// same two triangles with the same depth and the same alpha-tested texels.
    /// </summary>
    internal static bool ShadowTwins(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<ushort> indices, int q)
    {
        if (!StandardQuad(indices, q) || !StandardQuad(indices, q + 1)) return false;
        var a = vertices.Slice(q * 4, 4);
        var b = vertices.Slice(q * 4 + 4, 4);
        for (var j = 0; j < 4; j++)
        {
            if (!SameToShadow(a[j], b[(4 - j) & 3])) return false;
        }
        return true;
    }

    // Quad q indexed 0-1-2, 0-2-3 from its first vertex
    private static bool StandardQuad(ReadOnlySpan<ushort> indices, int q)
    {
        var i = indices.Slice(q * 6, 6);
        var v = q * 4;
        return i[0] == v && i[1] == v + 1 && i[2] == v + 2 && i[3] == v && i[4] == v + 2 && i[5] == v + 3;
    }

    // Equal in everything the shadow program reads (shadow-vertex.glsl): position, UV, slice, the sway bit and,
    // on a swaying vertex, the sway weight in the alpha byte
    private static bool SameToShadow(in Vertex a, in Vertex b) =>
        a.Position == b.Position && a.Uv == b.Uv && a.Layer == b.Layer && a.IsSwaying == b.IsSwaying
        && (!a.IsSwaying || a.PackedColor >> 24 == b.PackedColor >> 24);

    // Appends quad q of the rest (four own vertices, six own indices) at the end of the output
    private static void AddQuad(List<Vertex> vertices, List<ushort> indices, ReadOnlySpan<Vertex> rest,
        ReadOnlySpan<ushort> restIndices, int q)
    {
        var shift = vertices.Count - q * 4;
        vertices.AddRange(rest.Slice(q * 4, 4));
        foreach (var index in restIndices.Slice(q * 6, 6))
            indices.Add((ushort)(index + shift));
    }

    private static void AddRebased(List<ushort> indices, ReadOnlySpan<ushort> source, int baseVertex)
    {
        foreach (var index in source)
            indices.Add((ushort)(index + baseVertex));
    }
}
