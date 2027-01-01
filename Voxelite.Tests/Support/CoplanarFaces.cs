using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Tests.Support;

/// <summary>Finds the faces of posed body parts that lie in one plane and cover each other. Two that look the same way
/// z-fight. Two that look at each other are where one closed part touches another, hidden between them, so a moving part may
/// pass through that; at rest it is still a seam to avoid.</summary>
internal static class CoplanarFaces
{
    /// <summary>One triangle of a part where it is posed, with the sphere it fits in.</summary>
    internal readonly record struct Face(string Part, Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, Vector3 Middle, float Reach);

    // Blocks: closer planes than this flicker a few dozen blocks away; the least overlap that would be seen
    private const float Gap = 0.0015f;
    private const float LeastArea = 2e-5f;
    // The cosine of the angle (about one degree) up to which two faces count as parallel
    private const float Parallel = 0.99985f;

    /// <summary>The triangles of <paramref name="part"/> at <paramref name="world"/>, labeled <paramref name="name"/>.</summary>
    internal static IEnumerable<Face> Of(string name, PlayerRig.RigPart part, Matrix4x4 world)
    {
        var (vertices, indices) = PlayerRig.Bake(part, Matrix4x4.Identity);
        var points = vertices.Select(v => Vector3.Transform(v.Position, world)).ToArray();
        for (var i = 0; i < indices.Count; i += 3)
        {
            var (a, b, c) = (points[indices[i]], points[indices[i + 1]], points[indices[i + 2]]);
            var middle = (a + b + c) / 3f;
            var reach = MathF.Max(Vector3.Distance(a, middle), MathF.Max(Vector3.Distance(b, middle), Vector3.Distance(c, middle)));
            yield return new Face(name, a, b, c, Vector3.Normalize(Vector3.Cross(b - a, c - a)), middle, reach);
        }
    }

    /// <summary>The first pair among <paramref name="faces"/> that shares a plane, or null; with <paramref name="touching"/>
    /// also two that look at each other.</summary>
    internal static (Face First, Face Second)? Find(IReadOnlyList<Face> faces, bool touching = false)
    {
        for (var i = 0; i < faces.Count; i++)
            for (var j = i + 1; j < faces.Count; j++)
                if (Fight(faces[i], faces[j], touching)) return (faces[i], faces[j]);
        return null;
    }

    /// <summary>The first of <paramref name="ones"/> that shares a plane with one of <paramref name="others"/>, whichever way the
    /// two look if <paramref name="touching"/>, or null.</summary>
    internal static (Face One, Face Other)? FindBetween(IReadOnlyList<Face> ones, IReadOnlyList<Face> others, bool touching = false)
    {
        foreach (var one in ones)
            foreach (var other in others)
                if (Fight(one, other, touching)) return (one, other);
        return null;
    }

    private static bool Fight(in Face first, in Face second, bool touching)
    {
        var turn = Vector3.Dot(first.Normal, second.Normal);
        if ((touching ? MathF.Abs(turn) : turn) < Parallel) return false;
        var reach = first.Reach + second.Reach;
        if (Vector3.DistanceSquared(first.Middle, second.Middle) > reach * reach) return false;

        // The first face cut down to the prism the second one spans along its normal
        List<Vector3> shared = [first.A, first.B, first.C];
        foreach (var (from, to) in new[] { (second.A, second.B), (second.B, second.C), (second.C, second.A) })
            shared = Cut(shared, from, Vector3.Cross(second.Normal, to - from));
        if (shared.Count < 3) return false;
        var area = Vector3.Zero;
        for (var i = 2; i < shared.Count; i++) area += Vector3.Cross(shared[i - 1] - shared[0], shared[i] - shared[0]) * 0.5f;
        var center = shared.Aggregate(Vector3.Zero, (sum, p) => sum + p) / shared.Count;
        return area.Length() > LeastArea && MathF.Abs(Vector3.Dot(center - second.A, second.Normal)) < Gap;
    }

    // What of the polygon lies on the inner side of the plane through point
    private static List<Vector3> Cut(List<Vector3> polygon, Vector3 point, Vector3 inward)
    {
        var kept = new List<Vector3>();
        for (var i = 0; i < polygon.Count; i++)
        {
            var (from, to) = (polygon[i], polygon[(i + 1) % polygon.Count]);
            var (a, b) = (Vector3.Dot(from - point, inward), Vector3.Dot(to - point, inward));
            if (a >= 0f) kept.Add(from);
            if (a >= 0f != b >= 0f) kept.Add(Vector3.Lerp(from, to, a / (a - b)));
        }
        return kept;
    }
}
