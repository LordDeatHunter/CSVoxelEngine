using System;
using System.Numerics;

namespace VoxelEngine.Data;

public readonly struct Frustum
{
    // Individual fields instead of a Plane[] so constructing a frustum every frame is allocation-free
    private readonly Plane _left, _right, _bottom, _top, _near, _far;

    public Frustum(Matrix4x4 m)
    {
        _left = MakePlane(
            m.M14 + m.M11,
            m.M24 + m.M21,
            m.M34 + m.M31,
            m.M44 + m.M41
        );

        _right = MakePlane(
            m.M14 - m.M11,
            m.M24 - m.M21,
            m.M34 - m.M31,
            m.M44 - m.M41
        );

        _bottom = MakePlane(
            m.M14 + m.M12,
            m.M24 + m.M22,
            m.M34 + m.M32,
            m.M44 + m.M42
        );

        _top = MakePlane(
            m.M14 - m.M12,
            m.M24 - m.M22,
            m.M34 - m.M32,
            m.M44 - m.M42
        );

        _near = MakePlane(
            m.M13,
            m.M23,
            m.M33,
            m.M43
        );

        _far = MakePlane(
            m.M14 - m.M13,
            m.M24 - m.M23,
            m.M34 - m.M33,
            m.M44 - m.M43
        );
    }

    /// <summary>How many planes a frustum has, <see cref="CopyPlanes"/>' length.</summary>
    internal const int PlaneCount = 6;

    /// <summary>Writes the six normalized planes: left, right, bottom, top, near, far.</summary>
    internal void CopyPlanes(Span<Plane> planes)
    {
        planes[0] = _left;
        planes[1] = _right;
        planes[2] = _bottom;
        planes[3] = _top;
        planes[4] = _near;
        planes[5] = _far;
    }

    private static Plane MakePlane(float a, float b, float c, float d)
    {
        var plane = new Plane(a, b, c, d);
        plane.Normalize();
        return plane;
    }

    public bool IntersectsAABB(Vector3 min, Vector3 max) =>
        InFront(in _left, min, max) &&
        InFront(in _right, min, max) &&
        InFront(in _bottom, min, max) &&
        InFront(in _top, min, max) &&
        InFront(in _near, min, max) &&
        InFront(in _far, min, max);

    /// <summary>
    /// Whether a mesh whose vertices lie in the box <paramref name="localMin"/>..<paramref name="localMax"/> may
    /// rasterize when drawn with <paramref name="model"/> through this frustum's matrix: the box carried to world
    /// space (its world-axis bounds, which hold every vertex), grown by <see cref="DrawSlackBlocks"/>, against every
    /// plane but the near one. That plane is the Direct3D z_clip &gt;= 0 plane of the System.Numerics projections, but
    /// GL clips at z_clip &gt;= -w, past it (see <c>SkyConfig.CloudTileCullMarginBlocks</c>); the side planes still
    /// reject what lies behind a perspective eye. False only for a draw that cannot touch a pixel, so skipping it
    /// changes nothing on screen. The shader must not move the vertices (sway, waves), as it never does for a model.
    /// </summary>
    public bool MayDraw(in Matrix4x4 model, Vector3 localMin, Vector3 localMax)
    {
        WorldBox(model, localMin, localMax, out var min, out var max);
        return MayDrawBox(min, max);
    }

    /// <summary>
    /// The world-axis box holding a mesh box <paramref name="localMin"/>..<paramref name="localMax"/> drawn with
    /// <paramref name="model"/>, grown by <see cref="DrawSlackBlocks"/>: what <see cref="MayDraw"/> tests, for a
    /// caller that tests it against more than one region.
    /// </summary>
    public static void WorldBox(in Matrix4x4 model, Vector3 localMin, Vector3 localMax, out Vector3 min, out Vector3 max)
    {
        var center = Vector3.Transform((localMin + localMax) * 0.5f, model);
        var half = (localMax - localMin) * 0.5f;
        // Arvo: the world half extent along each axis is the absolute rotation-scale rows weighted by the local one
        var extent = new Vector3(
            MathF.Abs(model.M11) * half.X + MathF.Abs(model.M21) * half.Y + MathF.Abs(model.M31) * half.Z,
            MathF.Abs(model.M12) * half.X + MathF.Abs(model.M22) * half.Y + MathF.Abs(model.M32) * half.Z,
            MathF.Abs(model.M13) * half.X + MathF.Abs(model.M23) * half.Y + MathF.Abs(model.M33) * half.Z)
            + new Vector3(DrawSlackBlocks);
        min = center - extent;
        max = center + extent;
    }

    /// <summary><see cref="MayDraw"/> for a world box already carried by <see cref="WorldBox"/>.</summary>
    public bool MayDrawBox(Vector3 min, Vector3 max) =>
        InFront(in _left, min, max) &&
               InFront(in _right, min, max) &&
               InFront(in _bottom, min, max) &&
               InFront(in _top, min, max) &&
               InFront(in _far, min, max);

    /// <summary>How far <see cref="MayDraw"/> grows a box: float slack between the planes evaluated here and the
    /// GPU's transform of the same vertices.</summary>
    public const float DrawSlackBlocks = 0.05f;

    private static bool InFront(in Plane plane, Vector3 min, Vector3 max)
    {
        // Test the AABB corner furthest along the plane normal
        var p = new Vector3(
            plane.Normal.X >= 0 ? max.X : min.X,
            plane.Normal.Y >= 0 ? max.Y : min.Y,
            plane.Normal.Z >= 0 ? max.Z : min.Z
        );

        return plane.DistanceToPoint(p) >= 0;
    }
}
