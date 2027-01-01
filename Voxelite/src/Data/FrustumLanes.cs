using System;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace VoxelEngine.Data;

/// <summary>
/// <see cref="Frustum.IntersectsAABB"/> for eight equal cubes at once, given by their low corners: each plane's offset
/// already holds the step from the low corner to the cube corner furthest along the plane's normal, so a cube costs one dot
/// product a plane. The two tests agree on every cube that is not within float rounding of touching a plane.
/// </summary>
public readonly struct FrustumLanes
{
    private readonly Vector4 _left, _right, _bottom, _top, _near, _far;

    /// <param name="frustum">The frustum to test against.</param>
    /// <param name="size">The cubes' edge length.</param>
    /// <param name="margin">How far every cube is grown on each side: what its contents may be drawn past it.</param>
    public FrustumLanes(in Frustum frustum, float size, float margin = 0f)
    {
        Span<Plane> planes = stackalloc Plane[Frustum.PlaneCount];
        frustum.CopyPlanes(planes);
        _left = Reach(planes[0], size, margin);
        _right = Reach(planes[1], size, margin);
        _bottom = Reach(planes[2], size, margin);
        _top = Reach(planes[3], size, margin);
        _near = Reach(planes[4], size, margin);
        _far = Reach(planes[5], size, margin);
    }

    private static Vector4 Reach(Plane plane, float size, float margin) => new(plane.Normal,
        plane.D + size * (MathF.Max(plane.Normal.X, 0f) + MathF.Max(plane.Normal.Y, 0f) + MathF.Max(plane.Normal.Z, 0f))
                + margin * (MathF.Abs(plane.Normal.X) + MathF.Abs(plane.Normal.Y) + MathF.Abs(plane.Normal.Z)));

    /// <summary>All bits set in the lanes whose cube intersects the frustum.</summary>
    public Vector256<float> Intersects(Vector256<float> x, Vector256<float> y, Vector256<float> z) =>
        InFront(_left, x, y, z) & InFront(_right, x, y, z) & InFront(_bottom, x, y, z)
        & InFront(_top, x, y, z) & InFront(_near, x, y, z) & InFront(_far, x, y, z);

    private static Vector256<float> InFront(Vector4 plane, Vector256<float> x, Vector256<float> y, Vector256<float> z) =>
        Vector256.GreaterThanOrEqual(
            x * plane.X + y * plane.Y + z * plane.Z + Vector256.Create(plane.W), Vector256<float>.Zero);
}
