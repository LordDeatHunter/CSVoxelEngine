using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Rendering.Geometry;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Per-thread builder of a chunk's depth-only shadow caster mesh, filled by the greedy pass
/// (<see cref="ChunkMesher.EmitGreedyFaces"/>) and laid out by <see cref="Compose"/> as one opaque list
/// <c>[solid | moved | rest | fins | spread | casters]</c>:
/// the visible quads of every solid caster face (<see cref="BlockType.SolidCasterFaces"/>) first, then every other
/// opaque quad, the leaf fringe fins (<see cref="LeafFringe"/>) and the overlays of the top spread (<see cref="TopSpread"/>) last of
/// them, then this builder's merged quads. The
/// camera and mirror draw everything before the casters, the shadow cascades the rest onward, so a caster face is drawn
/// once in each; a chunk past the spread's reach stops its camera range before the spread, one past the leaf fringe
/// distance before the fins (<see cref="FringeDistance"/>).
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
        current.SolidFaceEnds = default;
        current._casterVertices.Clear();
        current._casterIndices.Clear();
        current._casterIndexOffset = 0;
        return current;
    }

    /// <summary>The visible quads of the solid caster faces, indexed from 0; the greedy pass emits them here.</summary>
    internal readonly List<Vertex> SolidVertices = new();
    internal readonly List<uint> SolidIndices = new();
    internal uint SolidIndexOffset;

    /// <summary>Where each face direction's bucket of <see cref="SolidIndices"/> ends (<see cref="EndSolidFace"/>).</summary>
    internal FaceBucketEnds SolidFaceEnds;

    /// <summary>Closes face <paramref name="face"/>'s bucket of the solid part: the greedy pass emits the faces one
    /// direction after the other, so every solid quad so far belongs to this face or an earlier one.</summary>
    internal void EndSolidFace(int face) => SolidFaceEnds[face] = SolidIndices.Count;

    // The merged depth-only quads, indexed from 0
    private readonly List<Vertex> _casterVertices = new();
    private readonly List<uint> _casterIndices = new();
    private uint _casterIndexOffset;

    /// <summary>The current face slice's solid caster faces: bit <c>col</c> of row <c>row</c>, in the greedy pass's
    /// row/col convention for the face's axis. <see cref="EmitSlice"/> consumes and clears it.</summary>
    internal readonly ushort[] Rows = new ushort[Size];

    /// <summary>
    /// Merges the slice's solid caster faces (<see cref="Rows"/>) into the widest, then tallest, rectangles and
    /// emits each as one quad on face <paramref name="f"/>'s plane at <paramref name="depth"/>, wound and placed
    /// exactly like <see cref="ChunkMesher.EmitGreedyRun"/>'s, with plain vertices (<see cref="AddCasterQuad"/>).
    /// </summary>
    internal void EmitSlice(int f, int axis, int depth)
    {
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

                AddCasterQuad(f, origin, extent);
            }
            Rows[row] = 0;
        }
    }

    // One plain caster quad on face f's corners of the box origin + extent: no sway, full alpha, UV 0 on
    // BlockType.SolidCasterTile, since the shadow program reads nothing else of a non-swaying vertex
    private void AddCasterQuad(int f, Vector3 origin, Vector3 extent)
    {
        var (normal, corners) = CubeFaces[f];
        var quad = QuadIndices.AddQuad(_casterVertices, _casterIndices, ref _casterIndexOffset);
        for (var j = 0; j < quad.Length; j++)
            quad[j] = new Vertex(origin + corners[j] * extent, 255, 255, 255, 255, Vector2.Zero,
                BlockType.SolidCasterTile, normal: normal);
    }

    /// <summary>
    /// Lays the build out as <c>[solid | moved | rest | fins | spread | casters]</c> in pooled lists of the right size class, indexed
    /// like every mesh by the <see cref="QuadIndices"/> pattern. The rest is the build scratch pair
    /// <paramref name="restVertices"/>/<paramref name="restIndices"/>, which goes back to <paramref name="pool"/>; the
    /// moved quads are the rest's quads the shadow range does without, still drawn in build order before the rest:
    /// the first of two twins (the same quad wound the other way, a leaf fringe fin's or a cross plant's two sides,
    /// <see cref="ShadowTwins"/>: the depth pass draws both windings, so the second alone writes the same depth) and
    /// the solid axis-aligned rectangles <see cref="CoalesceRectangles"/> merges into fewer caster quads (tree wood's
    /// boxes and shells, snow layers). <paramref name="casterIndexStart"/> is where the shadow range starts and
    /// <paramref name="casterIndexCount"/> how many trailing indices only it draws. The leaf fringe fins (twin pairs on a
    /// fringe slice, <see cref="BlockType.IsFringeLayer"/>) leave the rest for the fins part, every pair's first quads
    /// then every pair's second, starting at <paramref name="finIndexStart"/> and <paramref name="finIndexCount"/> long,
    /// so the fins are one tail of the camera range a far chunk leaves off, the mirror (which draws both windings) can
    /// stop after the first halves, and the shadow range takes the second halves on to the casters. The spread's overlays
    /// (<see cref="TopSpread.IsOverlay"/>) leave the rest too, for the <paramref name="spreadIndexCount"/> indices after
    /// the fins, still behind the tops they lie on.
    /// </summary>
    internal (List<Vertex> Vertices, List<uint> Indices) Compose(MeshBufferPool pool,
        List<Vertex> restVertices, List<uint> restIndices, out int casterIndexStart, out int casterIndexCount,
        out int finIndexStart, out int finIndexCount, out int spreadIndexCount)
    {
        var rest = MemoryMarshal.Cast<Vertex, VertexQuad>(CollectionsMarshal.AsSpan(restVertices));
        var (moved, fins, spread) = (_moved, _fins, _spread);
        moved.Clear();
        fins.Clear();
        spread.Clear();
        if (_leaves.Length < rest.Length) _leaves = new bool[Math.Max(rest.Length, _leaves.Length * 2)];
        var leaves = _leaves.AsSpan(0, rest.Length);
        leaves.Clear();
        for (var q = 0; q + 1 < rest.Length; q++)
        {
            if (!ShadowTwins(in rest[q], in rest[q + 1])) continue;
            leaves[q] = true;
            q++;
        }
        CoalesceRectangles(rest, leaves);
        for (var q = 0; q < rest.Length; q++)
        {
            if (!leaves[q])
            {
                if (!TopSpread.IsOverlay(in rest[q][0])) continue;
                spread.Add(q);
                leaves[q] = true;
            }
            // A twin pair's first quad on a fringe slice: the pair is a fin (a twin is never coalesced)
            else if (q + 1 < rest.Length && BlockType.IsFringeLayer(rest[q][0].Layer))
            {
                fins.Add(q++);
                leaves[q] = true;
            }
            else
                moved.Add(q);
        }

        var solid = CollectionsMarshal.AsSpan(SolidVertices);
        var casters = CollectionsMarshal.AsSpan(_casterVertices);
        var vertexCount = solid.Length + restVertices.Count + casters.Length;
        var (vertices, indices) = pool.RentBuilt(vertexCount, QuadIndices.CountFor(vertexCount));
        CollectionsMarshal.SetCount(vertices, vertexCount);
        CollectionsMarshal.SetCount(indices, QuadIndices.CountFor(vertexCount));
        QuadIndices.Fill(CollectionsMarshal.AsSpan(indices));

        // Each part in build order
        var output = CollectionsMarshal.AsSpan(vertices);
        solid.CopyTo(output);
        casters.CopyTo(output[^casters.Length..]);
        var quads = MemoryMarshal.Cast<Vertex, VertexQuad>(output[solid.Length..]);
        var next = 0;
        foreach (var q in moved)
            quads[next++] = rest[q];
        for (var q = 0; q < rest.Length;)
        {
            // A run of quads that stay, up to the next one that leaves for another part
            var run = leaves[q..].IndexOf(true);
            if (run < 0) run = rest.Length - q;
            rest.Slice(q, run).CopyTo(quads[next..]);
            next += run;
            q += run;
            while (q < rest.Length && leaves[q]) q++;
        }
        foreach (var q in fins)
            quads[next++] = rest[q];
        foreach (var q in fins)
            quads[next++] = rest[q + 1];
        foreach (var q in spread)
            quads[next++] = rest[q];
        pool.ReturnBuildScratch(restVertices, restIndices);

        casterIndexStart = SolidIndices.Count + moved.Count * QuadIndices.IndicesPerQuad;
        casterIndexCount = _casterIndices.Count;
        finIndexCount = fins.Count * 2 * QuadIndices.IndicesPerQuad;
        spreadIndexCount = spread.Count * QuadIndices.IndicesPerQuad;
        finIndexStart = indices.Count - casterIndexCount - spreadIndexCount - finIndexCount;
        return (vertices, indices);
    }

    // The quads Compose moves out of the shadow range, ascending
    private readonly List<int> _moved = new();

    // The first quad of every leaf fringe fin's twin pair, which Compose lays out as the fins part, ascending
    private readonly List<int> _fins = new();

    // The top spread's overlays, which Compose lays out behind the fins, ascending
    private readonly List<int> _spread = new();

    // Whether each quad of the rest leaves it for one of those three
    private bool[] _leaves = [];

    // One solid axis-aligned rectangle of CoalesceRectangles: its face, its plane along the face's axis, its extent
    // along the two other axes (a = axis + 1, b = axis + 2, mod 3) and the rest quads it covers, as a linked list
    private struct Rectangle
    {
        public int Face;
        public float Plane, AMin, AMax, BMin, BMax;
        public int Head, Tail, Count;
    }

    private List<Rectangle> _rectangles = new(), _merged = new();
    private int[] _nextQuad = [];

    // Where a rectangle comes in a merge pass: by face and plane, by its extent across the merge axis, then by its start along it
    private readonly record struct MergeOrder(ulong Plane, ulong Across, uint Start, int Rectangle) : IComparable<MergeOrder>
    {
        public int CompareTo(MergeOrder other)
        {
            if (Plane != other.Plane) return Plane < other.Plane ? -1 : 1;
            if (Across != other.Across) return Across < other.Across ? -1 : 1;
            return Start.CompareTo(other.Start);
        }
    }

    private readonly List<MergeOrder> _order = new();

    /// <summary>
    /// Merges the rest's solid axis-aligned rectangles (<see cref="SolidRectangle"/>; not yet flagged) that share a
    /// whole edge in one plane and face, first along their b axis, then along their a axis, emits each merge of two or
    /// more as one caster quad and flags its quads moved. The union of two rectangles that share a whole edge is the
    /// rectangle the merge emits, so the depth map covers the same points at the same depth.
    /// </summary>
    private void CoalesceRectangles(ReadOnlySpan<VertexQuad> rest, Span<bool> flags)
    {
        _rectangles.Clear();
        if (_nextQuad.Length < flags.Length) _nextQuad = new int[Math.Max(flags.Length, _nextQuad.Length * 2)];
        var opaque = TextureAtlas.TileOpaque;
        for (var q = 0; q < flags.Length; q++)
        {
            if (flags[q] || !SolidRectangle(in rest[q], q, opaque, out var rectangle)) continue;
            _nextQuad[q] = -1;
            _rectangles.Add(rectangle);
        }
        if (_rectangles.Count < 2) return;

        MergeRuns(alongB: true);
        MergeRuns(alongB: false);

        foreach (var r in _rectangles)
        {
            if (r.Count < 2) continue;
            for (var q = r.Head; q >= 0; q = _nextQuad[q])
                flags[q] = true;
            EmitRectangle(r);
        }
    }

    // One merge pass: sorts the rectangles so that runs that may join lie next to each other, then folds each run of
    // rectangles that touch end to start along the merge axis and match across it
    private void MergeRuns(bool alongB)
    {
        var order = _order;
        order.Clear();
        foreach (ref readonly var r in CollectionsMarshal.AsSpan(_rectangles))
            order.Add(new MergeOrder((ulong)r.Face << 32 | Ordered(r.Plane),
                alongB ? (ulong)Ordered(r.AMin) << 32 | Ordered(r.AMax) : (ulong)Ordered(r.BMin) << 32 | Ordered(r.BMax),
                Ordered(alongB ? r.BMin : r.AMin), order.Count));
        CollectionsMarshal.AsSpan(order).Sort();

        var from = CollectionsMarshal.AsSpan(_rectangles);
        var merged = _merged;
        merged.Clear();
        foreach (var place in order)
        {
            ref readonly var current = ref from[place.Rectangle];
            if (merged.Count > 0)
            {
                ref var last = ref CollectionsMarshal.AsSpan(merged)[^1];
                var joins = last.Face == current.Face && last.Plane == current.Plane && (alongB
                    ? last.AMin == current.AMin && last.AMax == current.AMax && last.BMax == current.BMin
                    : last.BMin == current.BMin && last.BMax == current.BMax && last.AMax == current.AMin);
                if (joins)
                {
                    if (alongB) last.BMax = current.BMax;
                    else last.AMax = current.AMax;
                    _nextQuad[last.Tail] = current.Head;
                    last.Tail = current.Tail;
                    last.Count += current.Count;
                    continue;
                }
            }
            merged.Add(current);
        }
        (_rectangles, _merged) = (merged, _rectangles);
    }

    // A code that compares like the coordinate does (both zeros alike)
    private static uint Ordered(float coordinate)
    {
        var bits = BitConverter.SingleToUInt32Bits(coordinate + 0f);
        return bits >> 31 != 0 ? ~bits : bits | 1u << 31;
    }

    /// <summary>
    /// Whether rest quad <paramref name="q"/> is a solid axis-aligned rectangle: its four corners are the four corners
    /// of a rectangle in a plane across its face's axis, split 0-1-2, 0-2-3 along a diagonal, and none sways and its
    /// slice is fully opaque (<see cref="TextureAtlas.TileOpaque"/>), so the shadow pass's alpha test passes on all of
    /// it and only its position matters.
    /// </summary>
    private static bool SolidRectangle(in VertexQuad quad, int q, IReadOnlyList<bool> opaque, out Rectangle rectangle)
    {
        rectangle = default;
        var layer = quad[0].Layer;
        if (layer >= opaque.Count || !opaque[layer]) return false;
        for (var j = 0; j < 4; j++)
        {
            if (quad[j].IsSwaying || quad[j].Layer != layer) return false;
        }

        var face = quad[0].Normal & 7;
        if (face > 5) return false;
        var axis = ChunkMesher.FaceAxis[face];
        var (a, b, c, d) = (quad[0].Position.AsVector128(), quad[1].Position.AsVector128(),
            quad[2].Position.AsVector128(), quad[3].Position.AsVector128());
        var min = Vector128.Min(Vector128.Min(a, b), Vector128.Min(c, d));
        var max = Vector128.Max(Vector128.Max(a, b), Vector128.Max(c, d));
        // Flat across the face's axis and only there, then every vertex on a corner, and the 0-2 and 1-3 diagonals each
        // joining opposite corners: the four are the rectangle's four corners and the two triangles cover it
        var flat = 1u << axis;
        if (SameAxes(min, max) != flat || SameAxes(a, b) == AllAxes || SameAxes(b, c) == AllAxes
            || (OnBounds(a) & OnBounds(b) & OnBounds(c) & OnBounds(d)) != AllAxes
            || SameAxes(a, c) != flat || SameAxes(b, d) != flat) return false;

        int aAxis = (axis + 1) % 3, bAxis = (axis + 2) % 3;
        rectangle = new Rectangle
        {
            Face = face, Plane = a[axis], AMin = min[aAxis], AMax = max[aAxis], BMin = min[bAxis], BMax = max[bAxis],
            Head = q, Tail = q, Count = 1,
        };
        return true;

        uint OnBounds(Vector128<float> corner) => SameAxes(corner, min) | SameAxes(corner, max);
    }

    private const uint AllAxes = 7;

    // The axes, one bit each, on which two points have the same coordinate
    private static uint SameAxes(Vector128<float> p, Vector128<float> q) =>
        Vector128.Equals(p, q).ExtractMostSignificantBits() & AllAxes;

    // One merged rectangle as a plain caster quad on its face's corners, like EmitSlice's
    private void EmitRectangle(in Rectangle r)
    {
        var axis = ChunkMesher.FaceAxis[r.Face];
        Span<float> min = stackalloc float[3];
        Span<float> size = stackalloc float[3];
        min[axis] = r.Plane;
        min[(axis + 1) % 3] = r.AMin;
        size[(axis + 1) % 3] = r.AMax - r.AMin;
        min[(axis + 2) % 3] = r.BMin;
        size[(axis + 2) % 3] = r.BMax - r.BMin;
        var origin = new Vector3(min[0], min[1], min[2]);
        var extent = new Vector3(size[0], size[1], size[2]);
        AddCasterQuad(r.Face, origin, extent);
    }

    /// <summary>
    /// Whether <paramref name="second"/> is <paramref name="first"/> wound the other way, as the depth-only
    /// shadow program sees it: corners 0, 3, 2, 1 of one are corners 0, 1, 2, 3 of the other in position, UV, slice
    /// and sway (the sway weight too when it sways). Both split along the 0-2 diagonal, so the two cover the
    /// same two triangles with the same depth and the same alpha-tested texels.
    /// </summary>
    private static bool ShadowTwins(in VertexQuad first, in VertexQuad second)
    {
        for (var j = 0; j < 4; j++)
        {
            if (!SameToShadow(in first[j], in second[(4 - j) & 3])) return false;
        }
        return true;
    }

    // Equal in everything the shadow program reads (shadow-vertex.glsl): position, UV, slice, the sway bit and,
    // on a swaying vertex, the sway weight in the alpha byte and the stem code of a rooted plant
    private static bool SameToShadow(in Vertex a, in Vertex b) =>
        a.Position == b.Position && a.Uv == b.Uv && a.Layer == b.Layer && a.IsSwaying == b.IsSwaying
        && (!a.IsSwaying || a.PackedColor >> 24 == b.PackedColor >> 24 && a.IsRooted == b.IsRooted)
        && (!a.IsRooted || a.WaterSurface == b.WaterSurface);
}
