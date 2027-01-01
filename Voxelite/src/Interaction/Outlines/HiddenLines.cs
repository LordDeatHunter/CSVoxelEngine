using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction.Outlines;

/// <summary>
/// GL-free: what of an outline an eye would see if the object it is round stood there. A standing object hides the lines
/// behind it by its depth; one only previewed has none, and with every far edge showing through, a shape of many boxes (a
/// waystone) reads as a cage instead of an outline.
/// </summary>
internal static class HiddenLines
{
    // The triangle every point between the eye and the segment lies in, and one corner more for each plane that cuts it
    private const int MaxCorners = 3 + 6;

    /// <summary>Replaces <paramref name="visible"/> with the parts of <paramref name="lines"/> no box stands before, seen
    /// from <paramref name="eye"/>, all three in the same space. A box the eye is inside hides nothing.</summary>
    internal static void Remove(IReadOnlyList<HitboxUnionEdges.Segment> lines, BlockHitbox[] boxes, Vector3 eye,
        List<HitboxUnionEdges.Segment> visible)
    {
        visible.Clear();
        List<(float From, float To)> hidden = [];
        foreach (var line in lines)
        {
            hidden.Clear();
            foreach (var box in boxes)
                if (TryHide(line, box, eye, out var from, out var to))
                    hidden.Add((from, to));
            hidden.Sort();

            var shown = 0f;
            foreach (var (from, to) in hidden)
            {
                if (from > shown) Add(line, shown, from, visible);
                shown = MathF.Max(shown, to);
            }
            Add(line, shown, 1f, visible);
        }
    }

    private static void Add(in HitboxUnionEdges.Segment line, float from, float to, List<HitboxUnionEdges.Segment> visible)
    {
        const float shortest = 1e-3f;
        if (to - from > shortest)
            visible.Add(new HitboxUnionEdges.Segment(Vector3.Lerp(line.From, line.To, from), Vector3.Lerp(line.From, line.To, to)));
    }

    // The part of the line (0..1 along it) the box stands before. Every point between the eye and the line is
    // eye + s * (From - eye) + r * (To - From) with 0 <= r <= s <= 1, and lies before the line's point r / s; those inside
    // the box are a convex piece of that triangle, so its corners hold the least and the greatest r / s
    private static bool TryHide(in HitboxUnionEdges.Segment line, BlockHitbox box, Vector3 eye, out float from, out float to)
    {
        (from, to) = (float.MaxValue, float.MinValue);
        Vector3 start = line.From - eye, run = line.To - line.From, min = box.Min - eye, max = box.Max - eye;
        if (Contains(min, max)) return false;

        Span<Vector2> corners = stackalloc Vector2[MaxCorners];
        Span<Vector2> clipped = stackalloc Vector2[MaxCorners];
        (corners[0], corners[1], corners[2]) = (new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f));
        var count = 3;
        for (var axis = 0; axis < 3; axis++)
        {
            var slope = new Vector2(start[axis], run[axis]);
            count = Clip(corners[..count], slope, -min[axis], clipped);
            count = Clip(clipped[..count], -slope, max[axis], corners);
            if (count == 0) return false;
        }
        foreach (var corner in corners[..count])
        {
            // The eye touches the box
            if (corner.X < 1e-6f) return false;
            var along = corner.Y / corner.X;
            from = MathF.Min(from, along);
            to = MathF.Max(to, along);
        }
        return true;
    }

    // Whether the eye, the origin here, is inside
    private static bool Contains(Vector3 min, Vector3 max) =>
        min.X < 0f && min.Y < 0f && min.Z < 0f && max.X > 0f && max.Y > 0f && max.Z > 0f;

    // The corners of what of a convex polygon has slope * p + offset >= 0
    private static int Clip(ReadOnlySpan<Vector2> corners, Vector2 slope, float offset, Span<Vector2> result)
    {
        var count = 0;
        for (var i = 0; i < corners.Length; i++)
        {
            Vector2 here = corners[i], next = corners[(i + 1) % corners.Length];
            float a = Vector2.Dot(slope, here) + offset, b = Vector2.Dot(slope, next) + offset;
            if (a >= 0f) result[count++] = here;
            if (a >= 0f != b >= 0f) result[count++] = Vector2.Lerp(here, next, a / (a - b));
        }
        return count;
    }
}
