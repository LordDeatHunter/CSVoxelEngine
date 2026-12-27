using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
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
        var offset = (uint)_casterVertices.Count;
        for (var j = 0; j < 4; j++)
            _casterVertices.Add(new Vertex(origin + corners[j] * extent, 255, 255, 255, 255, Vector2.Zero,
                BlockType.SolidCasterTile, normal: normal));
        _casterIndices.Add(offset);
        _casterIndices.Add(offset + 1);
        _casterIndices.Add(offset + 2);
        _casterIndices.Add(offset);
        _casterIndices.Add(offset + 2);
        _casterIndices.Add(offset + 3);
    }

    /// <summary>
    /// Lays the build out as <c>[solid | moved | rest | fins | spread | casters]</c> in pooled lists of the right size class, every
    /// part's indices rebased to its place. The rest is the build scratch pair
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
    /// the fins, still behind the tops they lie on. The indices are 32-bit, so every part fits however dense the chunk.
    /// </summary>
    internal (List<Vertex> Vertices, List<uint> Indices) Compose(MeshBufferPool pool,
        List<Vertex> restVertices, List<uint> restIndices, out int casterIndexStart, out int casterIndexCount,
        out int finIndexStart, out int finIndexCount, out int spreadIndexCount)
    {
        var solidCount = SolidVertices.Count;
        var restCount = restVertices.Count;
        var restIndexCount = restIndices.Count;
        var rest = CollectionsMarshal.AsSpan(restVertices);
        var restIdx = CollectionsMarshal.AsSpan(restIndices);

        // Only quads of four own vertices and six own indices can move; any other layout keeps the rest as it is
        var quads = restCount / 4;
        var moved = _moved;
        var fins = _fins;
        moved.Clear();
        fins.Clear();
        var spread = _spread;
        spread.Clear();
        if (restIndexCount == quads * 6 && OwnQuads(restIdx))
        {
            if (_movedFlags.Length < quads) _movedFlags = new bool[Math.Max(quads, _movedFlags.Length * 2)];
            var flags = _movedFlags.AsSpan(0, quads);
            flags.Clear();
            for (var q = 0; q + 1 < quads; q++)
            {
                if (!ShadowTwins(rest, restIdx, q)) continue;
                flags[q] = true;
                q++;
            }
            CoalesceRectangles(rest, restIdx, flags);
            for (var q = 0; q < quads; q++)
            {
                if (!flags[q])
                {
                    if (TopSpread.IsOverlay(rest[q * 4])) spread.Add(q);
                    continue;
                }
                // A twin pair's first quad on a fringe slice: the pair is a fin (a twin is never coalesced)
                if (q + 1 < quads && BlockType.IsFringeLayer(rest[q * 4].Layer))
                    fins.Add(q++);
                else
                    moved.Add(q);
            }
        }

        var casterCount = _casterVertices.Count;
        var casterIndices = _casterIndices.Count;

        var (vertices, indices) = pool.RentBuilt(solidCount + restCount + casterCount,
            SolidIndices.Count + restIndexCount + casterIndices);
        vertices.AddRange(CollectionsMarshal.AsSpan(SolidVertices));
        indices.AddRange(CollectionsMarshal.AsSpan(SolidIndices));

        // The moved quads, then every other quad of the rest, each part in build order; with nothing to move the rest
        // goes over whole, whatever its layout
        var shadowStart = indices.Count + moved.Count * 6;
        finIndexCount = fins.Count * 12;
        spreadIndexCount = spread.Count * 6;
        if (moved.Count == 0 && fins.Count == 0 && spread.Count == 0)
        {
            vertices.AddRange(rest);
            AddRebased(indices, restIdx, solidCount);
        }
        else
        {
            foreach (var q in moved)
                AddQuad(vertices, indices, rest, restIdx, q);
            int nextMoved = 0, nextFin = 0, nextSpread = 0;
            for (var q = 0; q < quads; q++)
            {
                if (nextMoved < moved.Count && moved[nextMoved] == q)
                {
                    nextMoved++;
                    continue;
                }
                if (nextFin < fins.Count && fins[nextFin] == q)
                {
                    nextFin++;
                    q++;
                    continue;
                }
                if (nextSpread < spread.Count && spread[nextSpread] == q)
                {
                    nextSpread++;
                    continue;
                }
                AddQuad(vertices, indices, rest, restIdx, q);
            }
            foreach (var q in fins)
                AddQuad(vertices, indices, rest, restIdx, q);
            foreach (var q in fins)
                AddQuad(vertices, indices, rest, restIdx, q + 1);
            foreach (var q in spread)
                AddQuad(vertices, indices, rest, restIdx, q);
        }
        finIndexStart = indices.Count - spreadIndexCount - finIndexCount;
        pool.ReturnBuildScratch(restVertices, restIndices);

        vertices.AddRange(CollectionsMarshal.AsSpan(_casterVertices));
        AddRebased(indices, CollectionsMarshal.AsSpan(_casterIndices), solidCount + restCount);

        casterIndexStart = shadowStart;
        casterIndexCount = casterIndices;
        return (vertices, indices);
    }

    // The quads Compose moves out of the shadow range, ascending, and the same as one flag per rest quad
    private readonly List<int> _moved = new();

    // The first quad of every leaf fringe fin's twin pair, which Compose lays out as the fins part, ascending
    private readonly List<int> _fins = new();

    // The top spread's overlays, which Compose lays out behind the fins, ascending
    private readonly List<int> _spread = new();
    private bool[] _movedFlags = [];

    // One solid axis-aligned rectangle of CoalesceRectangles: its face, its plane along the face's axis, its extent
    // along the two other axes (a = axis + 1, b = axis + 2, mod 3) and the rest quads it covers, as a linked list
    private struct Rectangle
    {
        public int Face;
        public float Plane, AMin, AMax, BMin, BMax;
        public int Head, Tail, Count;
    }

    private readonly List<Rectangle> _rectangles = new();
    private int[] _nextQuad = [];

    /// <summary>
    /// Merges the rest's solid axis-aligned rectangles (<see cref="SolidRectangle"/>; not yet flagged) that share a
    /// whole edge in one plane and face, first along their b axis, then along their a axis, emits each merge of two or
    /// more as one caster quad and flags its quads moved. The union of two rectangles that share a whole edge is the
    /// rectangle the merge emits, so the depth map covers the same points at the same depth.
    /// </summary>
    private void CoalesceRectangles(ReadOnlySpan<Vertex> rest, ReadOnlySpan<uint> restIdx, Span<bool> flags)
    {
        var rectangles = _rectangles;
        rectangles.Clear();
        if (_nextQuad.Length < flags.Length) _nextQuad = new int[Math.Max(flags.Length, _nextQuad.Length * 2)];
        var opaque = TextureAtlas.TileOpaque;
        for (var q = 0; q < flags.Length; q++)
        {
            if (flags[q] || !SolidRectangle(rest, restIdx, q, opaque, out var rectangle)) continue;
            _nextQuad[q] = -1;
            rectangles.Add(rectangle);
        }
        if (rectangles.Count < 2) return;

        MergeRuns(alongB: true);
        MergeRuns(alongB: false);

        foreach (var r in rectangles)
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
        var rectangles = _rectangles;
        var span = CollectionsMarshal.AsSpan(rectangles);
        span.Sort(alongB ? CompareAlongB : CompareAlongA);
        var kept = 0;
        for (var i = 0; i < span.Length; i++)
        {
            var current = span[i];
            if (kept > 0)
            {
                ref var last = ref span[kept - 1];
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
            span[kept++] = current;
        }
        rectangles.RemoveRange(kept, rectangles.Count - kept);
    }

    private static int CompareAlongB(Rectangle x, Rectangle y)
    {
        var c = x.Face.CompareTo(y.Face);
        if (c == 0) c = x.Plane.CompareTo(y.Plane);
        if (c == 0) c = x.AMin.CompareTo(y.AMin);
        if (c == 0) c = x.AMax.CompareTo(y.AMax);
        return c != 0 ? c : x.BMin.CompareTo(y.BMin);
    }

    private static int CompareAlongA(Rectangle x, Rectangle y)
    {
        var c = x.Face.CompareTo(y.Face);
        if (c == 0) c = x.Plane.CompareTo(y.Plane);
        if (c == 0) c = x.BMin.CompareTo(y.BMin);
        if (c == 0) c = x.BMax.CompareTo(y.BMax);
        return c != 0 ? c : x.AMin.CompareTo(y.AMin);
    }

    /// <summary>
    /// Whether rest quad <paramref name="q"/> is a solid axis-aligned rectangle: its four corners are the four corners
    /// of a rectangle in a plane across its face's axis, split 0-1-2, 0-2-3 along a diagonal, and none sways and its
    /// slice is fully opaque (<see cref="TextureAtlas.TileOpaque"/>), so the shadow pass's alpha test passes on all of
    /// it and only its position matters.
    /// </summary>
    private static bool SolidRectangle(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices, int q,
        IReadOnlyList<bool> opaque, out Rectangle rectangle)
    {
        rectangle = default;
        if (!StandardQuad(indices, q)) return false;
        var quad = vertices.Slice(q * 4, 4);
        var layer = quad[0].Layer;
        if (layer >= opaque.Count || !opaque[layer]) return false;
        for (var j = 0; j < 4; j++)
        {
            if (quad[j].IsSwaying || quad[j].Layer != layer) return false;
        }

        var face = quad[0].Normal & 7;
        if (face > 5) return false;
        var axis = ChunkMesher.FaceAxis[face];
        int aAxis = (axis + 1) % 3, bAxis = (axis + 2) % 3;
        var plane = Component(quad[0].Position, axis);
        float aMin = float.MaxValue, aMax = float.MinValue, bMin = float.MaxValue, bMax = float.MinValue;
        for (var j = 0; j < 4; j++)
        {
            var p = quad[j].Position;
            if (Component(p, axis) != plane) return false;
            aMin = Math.Min(aMin, Component(p, aAxis));
            aMax = Math.Max(aMax, Component(p, aAxis));
            bMin = Math.Min(bMin, Component(p, bAxis));
            bMax = Math.Max(bMax, Component(p, bAxis));
        }
        if (!(aMin < aMax && bMin < bMax)
            || quad[1].Position == quad[0].Position || quad[1].Position == quad[2].Position) return false;
        // Every vertex on a corner, and the 0-2 and 1-3 diagonals each joining opposite corners: then the four are
        // the rectangle's four corners and the two triangles cover it
        for (var j = 0; j < 4; j++)
        {
            var p = quad[j].Position;
            var a = Component(p, aAxis);
            var b = Component(p, bAxis);
            if ((a != aMin && a != aMax) || (b != bMin && b != bMax)) return false;
            var o = quad[(j + 2) & 3].Position;
            if (Component(o, aAxis) == a || Component(o, bAxis) == b) return false;
        }

        rectangle = new Rectangle
        {
            Face = face, Plane = plane, AMin = aMin, AMax = aMax, BMin = bMin, BMax = bMax, Head = q, Tail = q, Count = 1,
        };
        return true;
    }

    private static float Component(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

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

    // Whether every quad q of the rest indexes only its own four vertices 4q..4q+3
    private static bool OwnQuads(ReadOnlySpan<uint> indices)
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
    internal static bool ShadowTwins(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices, int q)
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
    private static bool StandardQuad(ReadOnlySpan<uint> indices, int q)
    {
        var i = indices.Slice(q * 6, 6);
        var v = q * 4;
        return i[0] == v && i[1] == v + 1 && i[2] == v + 2 && i[3] == v && i[4] == v + 2 && i[5] == v + 3;
    }

    // Equal in everything the shadow program reads (shadow-vertex.glsl): position, UV, slice, the sway bit and,
    // on a swaying vertex, the sway weight in the alpha byte and the stem code of a rooted plant
    private static bool SameToShadow(in Vertex a, in Vertex b) =>
        a.Position == b.Position && a.Uv == b.Uv && a.Layer == b.Layer && a.IsSwaying == b.IsSwaying
        && (!a.IsSwaying || a.PackedColor >> 24 == b.PackedColor >> 24 && a.IsRooted == b.IsRooted)
        && (!a.IsRooted || a.WaterSurface == b.WaterSurface);

    // Appends quad q of the rest (four own vertices, six own indices) at the end of the output
    private static void AddQuad(List<Vertex> vertices, List<uint> indices, ReadOnlySpan<Vertex> rest,
        ReadOnlySpan<uint> restIndices, int q)
    {
        var shift = vertices.Count - q * 4;
        vertices.AddRange(rest.Slice(q * 4, 4));
        foreach (var index in restIndices.Slice(q * 6, 6))
            indices.Add((uint)(index + shift));
    }

    private static void AddRebased(List<uint> indices, ReadOnlySpan<uint> source, int baseVertex)
    {
        foreach (var index in source)
            indices.Add((uint)(index + baseVertex));
    }
}
