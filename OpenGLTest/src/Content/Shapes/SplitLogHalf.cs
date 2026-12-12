using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// One half of a log an axe is splitting on a stump: its baked model cut in two across X at the cell's middle. Every
/// quad is cropped to the half it lies in, its UVs cropped with it, so the bark and the end rings keep their pixel scale
/// instead of squashing the whole tile onto half the width; a quad lying on the cut is dropped. The newly exposed cut
/// face is the cross-section of the block's hitboxes at the cut (the whole cell for a log, the two walls of a hollow
/// log), wearing the log's <see cref="BlockType.SplitFaceTile"/> cropped like any face of a box. Cell-local space
/// (0..1), GL-free; the stump pass draws it (<c>StumpLogPass</c>).
/// </summary>
public static class SplitLogHalf
{
    /// <summary>Where the log is cut, across X in cell space.</summary>
    public const float Cut = 0.5f;

    /// <summary>
    /// The quads of one half: <paramref name="side"/> -1 keeps the half below <see cref="Cut"/> on X (its cut face looks
    /// toward +X), +1 the half above it.
    /// </summary>
    public static List<BakedQuad> Build(IReadOnlyList<BakedQuad> model, IReadOnlyList<BlockHitbox> boxes, ushort cutTile,
        int side)
    {
        var quads = new List<BakedQuad>(model.Count + boxes.Count);
        foreach (var quad in model)
        {
            if (Crop(quad, side) is { } kept)
                quads.Add(kept);
        }

        var face = side < 0 ? 3 : 2; // +X or -X in Chunk.CubeFaces order
        foreach (var box in boxes)
        {
            if (box.Min.X >= Cut || box.Max.X <= Cut) continue;
            var min = box.Min with { X = Cut };
            var max = box.Max with { X = Cut };
            ChunkFaceTables.BoxFaceCorners(min, max, face, out var a, out var b, out var c, out var d);
            Vector3[] positions = [a, b, c, d];
            var uvs = new Vector2[4];
            for (var i = 0; i < 4; i++)
                uvs[i] = ChunkFaceTables.CropUv(face, positions[i]);
            quads.Add(new BakedQuad(positions, uvs, new Vector3(-side, 0f, 0f), face, -1, false, true, cutTile));
        }
        return quads;
    }

    // The part of a quad on the kept side of the cut, with its UVs cropped to match, or null when nothing of it is there
    private static BakedQuad? Crop(BakedQuad quad, int side)
    {
        var minX = float.MaxValue;
        var maxX = float.MinValue;
        foreach (var position in quad.Positions)
        {
            minX = MathF.Min(minX, position.X);
            maxX = MathF.Max(maxX, position.X);
        }

        // Wholly on the kept side, wholly on the other (a quad lying on the cut counts as neither: the cut face replaces it)
        if (side < 0 ? maxX <= Cut && minX < Cut : minX >= Cut && maxX > Cut) return quad;
        if (side < 0 ? minX >= Cut : maxX <= Cut) return null;

        // A quad is a rectangle with affine UVs: express each clamped corner in the edges from corner 0 and read its UV
        // off the same weights
        var origin = quad.Positions[0];
        var edgeS = quad.Positions[1] - origin;
        var edgeT = quad.Positions[3] - origin;
        var uvS = quad.Uvs[1] - quad.Uvs[0];
        var uvT = quad.Uvs[3] - quad.Uvs[0];
        var positions = new Vector3[4];
        var uvs = new Vector2[4];
        for (var i = 0; i < 4; i++)
        {
            var position = quad.Positions[i];
            position.X = side < 0 ? MathF.Min(position.X, Cut) : MathF.Max(position.X, Cut);
            var offset = position - origin;
            var s = Vector3.Dot(offset, edgeS) / edgeS.LengthSquared();
            var t = Vector3.Dot(offset, edgeT) / edgeT.LengthSquared();
            positions[i] = position;
            uvs[i] = quad.Uvs[0] + s * uvS + t * uvT;
        }
        return quad with { Positions = positions, Uvs = uvs, IsFullFace = false };
    }
}
