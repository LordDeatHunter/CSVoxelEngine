using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// Cuts a block's own drawn geometry into the uneven, chunky boxes it crumbles into. Every drawn face is clipped to each
/// piece it runs through, so a piece wears exactly the part of the block it was cut from, UV, tile, tint and flags
/// included. A shape that is solid boxes (<see cref="PieceSolids"/>) is cut box by box, its pieces fill it exactly, and
/// each side the drawn geometry leaves open, a fresh cut or a face a neighbor hid, is closed with the tile the block wears
/// on that side (its underside for a level cut, so grass breaks open on dirt); glass stays open
/// (<see cref="PieceBody.Shell"/>). Any other shape is cut into the clipped
/// faces alone, each piece as big as what it holds. GL-free; the output lists accumulate until <see cref="Clear"/>.
/// </summary>
internal sealed class BlockCutter
{
    private const float Epsilon = 1e-3f;

    /// <summary>The pieces cut since <see cref="Clear"/> and their geometry.</summary>
    internal List<CutPiece> Pieces { get; } = [];
    internal List<Vertex> Vertices { get; } = [];
    internal List<uint> Indices { get; } = [];

    private readonly List<PieceFace> _faces = [];
    private readonly List<BlockHitbox> _solids = [];
    private readonly List<BlockHitbox> _boxes = [];
    private readonly List<PieceFace> _skin = [];
    private readonly float[] _covered = new float[6];
    private List<Vertex> _polygon = [];
    private List<Vertex> _clipped = [];

    internal void Clear()
    {
        Pieces.Clear();
        Vertices.Clear();
        Indices.Clear();
    }

    /// <summary>Takes back everything cut since the lists had these lengths.</summary>
    internal void CutBack(int pieces, int vertices, int indices)
    {
        Pieces.RemoveRange(pieces, Pieces.Count - pieces);
        Vertices.RemoveRange(vertices, Vertices.Count - vertices);
        Indices.RemoveRange(indices, Indices.Count - indices);
    }

    /// <summary>
    /// Cuts the cell-local geometry (<paramref name="vertices"/>, <paramref name="indices"/>) of the block at
    /// <paramref name="origin"/>, whose shape is meant to be <paramref name="shape"/>, into about
    /// <paramref name="cubePieces"/> pieces for a whole cube's volume and fewer for less. Returns whether it has a body to
    /// break: solid boxes, which the pieces then fill, or any model closed all round, unlike a plant's crossed sheets.
    /// </summary>
    internal bool Cut(List<Vertex> vertices, List<uint> indices, ReadOnlySpan<BlockHitbox> shape, Vector3 origin,
        PieceBody body, int cubePieces, Random random)
    {
        PieceFace.Gather(vertices, indices, _faces);
        if (_faces.Count == 0) return false;
        var solid = PieceSolids.TryFind(_faces, shape, _solids, out var bounds);
        if (!solid) _solids.Add(bounds);

        var total = 0f;
        foreach (var box in _solids) total += Volume(box);
        var wanted = Math.Clamp((int)MathF.Round(cubePieces * total), CrumbleConfig.MinPiecesPerBreak,
            CrumbleConfig.MaxPiecesPerBreak);
        // A break short of pieces takes them as big as they come
        var maxEdge = cubePieces < CrumbleConfig.PiecesPerCube / 2 ? float.MaxValue : CrumbleConfig.MaxPieceEdge;
        var left = CrumbleConfig.MaxPiecesPerBreak;
        for (var i = 0; i < _solids.Count; i++)
        {
            var box = _solids[i];
            var share = Math.Max(1, (int)MathF.Round(wanted * Volume(box) / MathF.Max(total, 1e-6f)));
            // Every box still to come keeps room for one piece
            Split(box, share, left - (_solids.Count - 1 - i), maxEdge, random);
            left -= _boxes.Count;
            foreach (var piece in _boxes)
                AddPiece(piece, box, solid, body, origin);
        }
        return solid || IsClosed();
    }

    // Whether faces look out of it on all sides but one at most (what it hangs from or stands on)
    private bool IsClosed()
    {
        var sides = 0u;
        foreach (var face in _faces)
            if (face.Side >= 0) sides |= 1u << face.Side;
        return BitOperations.PopCount(sides) >= 5;
    }

    private static float Volume(in BlockHitbox box) => box.Size.X * box.Size.Y * box.Size.Z;

    // Halves the box, the biggest piece first, until there are `count` of them and none is longer than maxEdge
    private void Split(in BlockHitbox box, int count, int most, float maxEdge, Random random)
    {
        _boxes.Clear();
        _boxes.Add(box);
        while (_boxes.Count < most)
        {
            int pick = -1, axis = 0;
            var best = 0f;
            for (var i = 0; i < _boxes.Count; i++)
            {
                var along = LongestAxis(_boxes[i].Size, random);
                var length = _boxes[i].Size[along];
                if (length < 2f * CrumbleConfig.MinPieceEdge) continue;
                var tooLong = length > maxEdge;
                if (!tooLong && _boxes.Count >= count) continue;
                var score = Volume(_boxes[i]) + (tooLong ? 1f : 0f);
                if (score <= best) continue;
                (best, pick, axis) = (score, i, along);
            }
            if (pick < 0) return;

            var whole = _boxes[pick];
            var share = MathUtils.Lerp(CrumbleConfig.CutShareMin, 1f - CrumbleConfig.CutShareMin, random.NextSingle());
            var cut = whole.Min[axis] + whole.Size[axis] * share;
            cut = MathF.Round(cut * CrumbleConfig.CutGridPerBlock) / CrumbleConfig.CutGridPerBlock;
            cut = Math.Clamp(cut, whole.Min[axis] + CrumbleConfig.MinPieceEdge, whole.Max[axis] - CrumbleConfig.MinPieceEdge);
            Vector3 low = whole.Max, high = whole.Min;
            low[axis] = cut;
            high[axis] = cut;
            _boxes[pick] = new BlockHitbox(whole.Min, low);
            _boxes.Add(new BlockHitbox(high, whole.Max));
        }
    }

    // The longest axis; between two about as long, either, so a cube is not always cut the same way
    private static int LongestAxis(Vector3 size, Random random)
    {
        var longest = 0;
        var best = 0f;
        for (var axis = 0; axis < 3; axis++)
        {
            var score = size[axis] * (1f + 0.2f * random.NextSingle());
            if (score <= best) continue;
            (longest, best) = (axis, score);
        }
        return longest;
    }

    private void AddPiece(in BlockHitbox piece, in BlockHitbox solidBox, bool solid, PieceBody body, Vector3 origin)
    {
        var firstVertex = Vertices.Count;
        var firstIndex = Indices.Count;
        Array.Clear(_covered);
        // What stands out from the one box a block is (an ore's rocks, a turf's fringe) goes with the pieces under it
        var reach = _solids.Count == 1 && solid ? Unbounded(piece, solidBox) : piece;
        foreach (var face in _faces)
        {
            if (!Clip(face, face.LiesIn(solidBox) ? piece : reach)) continue;
            Emit(_polygon);
            if (face.Side >= 0 && MathF.Abs(face.Plane - PieceFace.PlaneOf(piece, face.Side)) < Epsilon)
                _covered[face.Side] += PieceFace.AreaOf(_polygon);
        }

        var center = piece.Center;
        var half = piece.Size * 0.5f;
        if (!solid && !TryBounds(firstVertex, out center, out half)) return;
        for (var side = 0; side < 6 && solid && body != PieceBody.Shell; side++)
            if (_covered[side] < 0.9f * PieceFace.AreaOf(piece, side))
                Close(piece, solidBox, side);

        if (Indices.Count == firstIndex) return;
        for (var i = firstVertex; i < Vertices.Count; i++)
            Vertices[i] = Vertices[i] with { Position = Vertices[i].Position - center };
        Pieces.Add(new CutPiece(origin + center, half, firstIndex, Indices.Count - firstIndex, body));
    }

    // The piece's box without end on every side it shares with the box it was cut from
    private static BlockHitbox Unbounded(in BlockHitbox piece, in BlockHitbox solidBox)
    {
        const float far = 16f;
        Vector3 min = piece.Min, max = piece.Max;
        for (var axis = 0; axis < 3; axis++)
        {
            if (min[axis] <= solidBox.Min[axis] + Epsilon) min[axis] = -far;
            if (max[axis] >= solidBox.Max[axis] - Epsilon) max[axis] = far;
        }
        return new BlockHitbox(min, max);
    }

    // The box round everything emitted since firstVertex; false when nothing was
    private bool TryBounds(int firstVertex, out Vector3 center, out Vector3 half)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (var i = firstVertex; i < Vertices.Count; i++)
        {
            min = Vector3.Min(min, Vertices[i].Position);
            max = Vector3.Max(max, Vertices[i].Position);
        }
        center = (min + max) * 0.5f;
        // A lone flat face still needs a body to land on
        half = Vector3.Max((max - min) * 0.5f, new Vector3(1f / 32f));
        return Vertices.Count > firstVertex;
    }

    // Clips the face to the piece's box into _polygon; false when nothing of it is left. A face lying in the plane two
    // pieces share belongs to the one it is the outside of.
    private bool Clip(in PieceFace face, in BlockHitbox piece)
    {
        var flat = face.Side >= 0 ? PieceFace.AxisOf(face.Side) : -1;
        if (flat >= 0)
        {
            var behind = face.Plane - PieceFace.SignOf(face.Side) * Epsilon;
            if (behind < piece.Min[flat] || behind > piece.Max[flat]) return false;
        }

        _polygon.Clear();
        for (var i = 0; i < face.Count; i++) _polygon.Add(face[i]);
        for (var axis = 0; axis < 3; axis++)
        {
            if (axis == flat) continue;
            if (!ClipPlane(axis, piece.Min[axis], 1f) || !ClipPlane(axis, piece.Max[axis], -1f)) return false;
        }
        return PieceFace.AreaOf(_polygon) > 1e-6f;
    }

    // Keeps the part of _polygon on the `sign` side of one plane
    private bool ClipPlane(int axis, float plane, float sign)
    {
        _clipped.Clear();
        for (var i = 0; i < _polygon.Count; i++)
        {
            var from = _polygon[i];
            var to = _polygon[(i + 1) % _polygon.Count];
            var a = (from.Position[axis] - plane) * sign;
            var b = (to.Position[axis] - plane) * sign;
            if (a >= 0f) _clipped.Add(from);
            if (a * b < 0f) _clipped.Add(PieceFace.Between(from, to, a / (a - b)));
        }
        (_polygon, _clipped) = (_clipped, _polygon);
        return _polygon.Count >= 3;
    }

    private void Emit(List<Vertex> polygon)
    {
        var first = (uint)Vertices.Count;
        Vertices.AddRange(polygon);
        for (var i = 2u; i < polygon.Count; i++)
        {
            Indices.Add(first);
            Indices.Add(first + i - 1);
            Indices.Add(first + i);
        }
    }

    // Closes one open side of a piece with what the block wears there: the same direction's faces of the box it was cut
    // from, laid on the cut, an underside for a level cut either way
    private void Close(in BlockHitbox piece, in BlockHitbox solidBox, int side)
    {
        if (!FindSkin(solidBox, side)) return;
        ChunkFaceTables.BoxFaceCorners(piece.Min, piece.Max, side, out var a, out var b, out var c, out var d);
        foreach (var skin in _skin)
        {
            _polygon.Clear();
            _polygon.Add(skin.CutVertex(a, side));
            _polygon.Add(skin.CutVertex(b, side));
            _polygon.Add(skin.CutVertex(c, side));
            _polygon.Add(skin.CutVertex(d, side));
            Emit(_polygon);
        }
    }

    // The faces that dress a cut on `side`: the biggest of the first direction that has any, with every layer drawn on it
    // (a grass side's tinted fringe over its dirt)
    private bool FindSkin(in BlockHitbox solidBox, int side)
    {
        ReadOnlySpan<int> order = side switch
        {
            0 => [0, 1, 2, 3, 5, 4],
            1 => [1, 0, 3, 2, 5, 4],
            2 => [2, 3, 0, 1, 5, 4],
            3 => [3, 2, 1, 0, 5, 4],
            _ => [5, 4, 0, 1, 2, 3],
        };
        // A box whose own faces are all hidden borrows another's
        for (var pass = 0; pass < 2; pass++)
            foreach (var from in order)
            {
                _skin.Clear();
                var biggest = 0f;
                foreach (var face in _faces)
                    if (face.Side == from && face.Count == 4 && (pass == 1 || face.LiesIn(solidBox)))
                        biggest = MathF.Max(biggest, face.Area);
                if (biggest <= 1e-6f) continue;
                foreach (var face in _faces)
                    if (face.Side == from && face.Count == 4 && (pass == 1 || face.LiesIn(solidBox))
                        && face.Area > biggest * 0.99f && (_skin.Count == 0 || face.LiesOver(_skin[0])))
                        _skin.Add(face);
                return true;
            }
        return false;
    }
}
