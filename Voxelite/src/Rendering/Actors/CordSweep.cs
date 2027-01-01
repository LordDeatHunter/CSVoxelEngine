using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Rendering.Actors;

/// <summary>A square cord swept along a bent line, GL-free: each stretch is a box whose ends are cut to the bend, so no two
/// of its faces overlap. It wears the middle strip of a tile, where a rope block's own strand is drawn.</summary>
internal static class CordSweep
{
    // The strand in the middle of the tile: four of its 32 texels
    private const float StripStart = 14f / 32f;
    private const float StripWidth = 4f / 32f;

    /// <summary>The faces of a cord <paramref name="width"/> thick along <paramref name="line"/>, closed at its far end.</summary>
    internal static List<BakedQuad> Along(IReadOnlyList<Vector3> line, float width, ushort tile)
    {
        var quads = new List<BakedQuad>();
        if (line.Count < 2) return quads;
        var ring = new Vector3[4];
        var end = new Vector3[4];
        var along = Vector3.Normalize(line[1] - line[0]);
        var right = Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)) * (width / 2f);
        var up = Vector3.Cross(right, along);
        (ring[0], ring[1], ring[2], ring[3]) = (right + up, up - right, -right - up, right - up);

        // Texels as long as they are wide
        var perBlock = StripWidth / width;
        var gone = 0f;
        for (var i = 1; i < line.Count; i++)
        {
            var (from, to) = (line[i - 1], line[i]);
            var next = i + 1 < line.Count ? Vector3.Normalize(line[i + 1] - to) : along;
            // The plane halfway through the bend, which both stretches end on
            var cut = Vector3.Normalize(along + next);
            for (var k = 0; k < 4; k++)
            {
                var offset = ring[k] - along * Vector3.Dot(ring[k], along);
                end[k] = offset - along * (Vector3.Dot(offset, cut) / Vector3.Dot(along, cut));
            }
            for (var k = 0; k < 4; k++)
            {
                var other = (k + 1) % 4;
                Vector3[] corners = [from + ring[k], to + end[k], to + end[other], from + ring[other]];
                quads.Add(Face(corners, ring[k] + ring[other], tile, corner => new Vector2(
                    StripStart + (corner is 0 or 1 ? 0f : StripWidth),
                    (gone + Vector3.Dot(corners[corner] - from, along)) * perBlock)));
            }
            gone += Vector3.Distance(from, to);
            if (i + 1 == line.Count)
                quads.Add(Face([to + end[0], to + end[1], to + end[2], to + end[3]], along, tile, corner => new Vector2(
                    StripStart + (corner is 0 or 3 ? 0f : StripWidth), corner < 2 ? 0f : StripWidth)));
            (ring, end) = (end, ring);
            along = next;
        }
        return quads;
    }

    // A face turned to look outward, whichever way round its corners came
    private static BakedQuad Face(Vector3[] corners, Vector3 outward, ushort tile, Func<int, Vector2> uvAt)
    {
        Vector2[] uvs = [uvAt(0), uvAt(1), uvAt(2), uvAt(3)];
        if (Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), outward) < 0f)
        {
            corners = [corners[0], corners[3], corners[2], corners[1]];
            uvs = [uvs[0], uvs[3], uvs[2], uvs[1]];
        }
        var normal = Vector3.Normalize(outward);
        return new BakedQuad(corners, uvs, normal, ModelBaker.DominantFace(normal), -1, false, true, tile);
    }
}
