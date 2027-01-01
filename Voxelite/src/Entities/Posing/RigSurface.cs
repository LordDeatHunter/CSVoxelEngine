using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Posing;

/// <summary>
/// The skin of a rig as somewhere to pick points on: any point of its faces as likely as any other, in the pose it is
/// drawn in and with the color painted there, so what comes off a body comes off its own shape in its own colors. GL-free
/// and immutable.
/// </summary>
internal sealed class RigSurface
{
    // A part scaled to less than this share of its volume is put away, not shown
    private const float LeastVolume = 1e-3f;

    private readonly record struct Triangle(int Part, Vector3 A, Vector3 B, Vector3 C, Vector2 UvA, Vector2 UvB, Vector2 UvC);

    private readonly PlayerRig _rig;
    private readonly List<Triangle> _triangles = [];
    // The area of every triangle up to and with each one
    private readonly List<float> _areas = [];

    /// <param name="skeleton">The rig, whose part indices the points and the poses use.</param>
    /// <param name="keeps">Which of its parts, by name, points are picked on.</param>
    public RigSurface(RigSkeleton skeleton, Predicate<string> keeps)
    {
        Skeleton = skeleton;
        _rig = skeleton.Rig;
        var area = 0f;
        for (var part = 0; part < skeleton.Names.Length; part++)
        {
            if (!keeps(skeleton.Names[part])) continue;
            foreach (var cube in _rig.Parts[skeleton.Names[part]].Cubes)
            foreach (var face in cube.Outline())
                for (var i = 2; i < face.Positions.Length; i++)
                {
                    var (a, b, c) = (face.Positions[0], face.Positions[i - 1], face.Positions[i]);
                    area += Vector3.Cross(b - a, c - a).Length() * 0.5f;
                    _triangles.Add(new Triangle(part, a, b, c, face.Uvs[0], face.Uvs[i - 1], face.Uvs[i]));
                    _areas.Add(area);
                }
        }
    }

    public RigSkeleton Skeleton { get; }

    /// <summary>A random point of the skin with its parts at <paramref name="pose"/> (one matrix per
    /// <see cref="RigSkeleton.Names"/>); false when it fell on a hole of the skin or a part that is put away, or for a
    /// pose of another rig.</summary>
    public bool TryPick(Random random, ReadOnlySpan<Matrix4x4> pose, out SurfacePoint point)
    {
        point = default;
        if (_triangles.Count == 0 || pose.Length != Skeleton.Names.Length) return false;
        var found = _areas.BinarySearch(random.NextSingle() * _areas[^1]);
        var face = _triangles[Math.Min(found < 0 ? ~found : found, _triangles.Count - 1)];
        ref readonly var matrix = ref pose[face.Part];
        if (MathF.Abs(matrix.GetDeterminant()) < LeastVolume) return false;

        var (u, v) = (random.NextSingle(), random.NextSingle());
        if (u + v > 1f) (u, v) = (1f - u, 1f - v);
        if (ColorAt(face.UvA + (face.UvB - face.UvA) * u + (face.UvC - face.UvA) * v) is not { } linear) return false;
        var normal = Vector3.TransformNormal(Vector3.Cross(face.B - face.A, face.C - face.A), matrix);
        point = new SurfacePoint(face.Part, Vector3.Transform(face.A + (face.B - face.A) * u + (face.C - face.A) * v, matrix),
            normal.NormalizeSafeOr(Vector3.UnitY, 1e-10f), linear);
        return true;
    }

    // The skin's linear color at uv, null in a hole
    private Vector3? ColorAt(Vector2 uv)
    {
        var x = Math.Clamp((int)(uv.X * _rig.TextureWidth), 0, _rig.TextureWidth - 1);
        var y = Math.Clamp((int)(uv.Y * _rig.TextureHeight), 0, _rig.TextureHeight - 1);
        var texel = _rig.TexturePixels.AsSpan((y * _rig.TextureWidth + x) * 4, 4);
        return texel[3] < 128 ? null : ColorSpace.SrgbToLinear(new Vector3(texel[0], texel[1], texel[2]) / 255f);
    }
}
