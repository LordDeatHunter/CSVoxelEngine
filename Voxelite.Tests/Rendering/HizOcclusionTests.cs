using System;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Rendering;

/// <summary><see cref="HizOcclusion"/> and <see cref="HizPyramid"/> decide which chunks the opaque pass may skip, and
/// the skip must be exact.</summary>
public sealed class HizOcclusionTests
{
    private const int Width = 320;
    private const int Height = 180;

    /// <summary>Camera poses: eye, yaw, pitch, roll (radians), vertical FOV (degrees), aspect.</summary>
    private static readonly (Vector3 Eye, float Yaw, float Pitch, float Roll, float Fov, float Aspect)[] Poses =
    [
        (new Vector3(8f, 70f, 8f), 0f, 0f, 0f, 70f, 16f / 9f),
        (new Vector3(-120.5f, 40f, 300.25f), 2.1f, -0.6f, 0.05f, 90f, 21f / 9f),
        (new Vector3(2000f, 95f, -1500f), -1.3f, 1.2f, -0.1f, 55f, 4f / 3f),
        (new Vector3(30f, 64f, -45f), 3.5f, -1.5f, 0f, 75f, 1f),
        (new Vector3(-7f, 120f, 19f), 0.7f, 0.3f, 0.3f, 100f, 0.6f),
    ];

    private static Vector3 ViewDir(float yaw, float pitch) =>
        new(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Sin(yaw));

    /// <summary>A view the way <c>Camera.GetViewMatrix</c> builds one: roll turns the up vector.</summary>
    private static Matrix4x4 View(Vector3 eye, Vector3 dir, float roll)
    {
        var up = Vector3.Transform(Vector3.UnitY, Matrix4x4.CreateFromAxisAngle(dir, roll));
        return Matrix4x4.CreateLookAt(eye, eye + dir, up);
    }

    // Camera.NearPlane (private) is 0.2; the far plane is the camera's own.
    private static Matrix4x4 Projection(float fovDegrees, float aspect) =>
        Matrix4x4.CreatePerspectiveFieldOfView(fovDegrees * MathF.PI / 180f, aspect, 0.2f, Camera.FarPlane);

    private static Matrix4x4 PoseViewProj(int pose, out Vector3 eye, out Vector3 dir)
    {
        var p = Poses[pose];
        eye = p.Eye;
        dir = ViewDir(p.Yaw, p.Pitch);
        return View(eye, dir, p.Roll) * Projection(p.Fov, p.Aspect);
    }

    private static float Range(Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    /// <summary>A unit vector perpendicular to <paramref name="dir"/>.</summary>
    private static Vector3 Side(Vector3 dir) =>
        Vector3.Normalize(Vector3.Cross(dir, MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));

    /// <summary>
    /// Asserts that every sampled point of the box whose pixel is on the frame lands inside the rect
    /// with a window depth no nearer than the bound (less the half of the margin the CPU side may
    /// spend on float error). Returns how many boxes had bounds.
    /// </summary>
    private static int CheckBoxesContainTheirPoints(Random rng, in Matrix4x4 viewProj, Func<Random, (Vector3 Min, Vector3 Max)> box,
        int width, int height)
    {
        var bounded = 0;
        for (var b = 0; b < 300; b++)
        {
            var (min, max) = box(rng);
            if (HizOcclusion.ScreenBounds(viewProj, min, max, width, height, out var rect, out var near) != HizBounds.OnFrame) continue;
            bounded++;
            for (var s = 0; s < 60; s++)
            {
                var p = new Vector3(Range(rng, min.X, max.X), Range(rng, min.Y, max.Y), Range(rng, min.Z, max.Z));
                var c = Vector4.Transform(new Vector4(p, 1f), viewProj);
                Assert.True(c.W > 0f);
                var sx = (c.X / c.W * 0.5f + 0.5f) * width;
                var sy = (c.Y / c.W * 0.5f + 0.5f) * height;
                if (sx < 0f || sy < 0f || sx >= width || sy >= height) continue;
                var px = (int)MathF.Floor(sx);
                var py = (int)MathF.Floor(sy);
                Assert.InRange(px, rect.X0, rect.X1);
                Assert.InRange(py, rect.Y0, rect.Y1);
                Assert.True(0.5f * c.Z / c.W + 0.5f >= near - HizOcclusion.DepthMargin / 2f,
                    $"a point of the box is nearer than its bound ({near})");
            }
        }

        return bounded;
    }

    [Fact]
    public void ProjectedRectAndNearDepthContainEveryPointOfTheBox()
    {
        var rng = new Random(9);
        for (var pose = 0; pose < Poses.Length; pose++)
        {
            var viewProj = PoseViewProj(pose, out var eye, out var dir);
            var side = Side(dir);
            var up = Vector3.Cross(side, dir);
            var bounded = CheckBoxesContainTheirPoints(rng, viewProj, r =>
            {
                var center = eye + dir * Range(r, 2f, 600f) + side * Range(r, -300f, 300f) + up * Range(r, -200f, 200f);
                var half = new Vector3(Range(r, 0.2f, 20f), Range(r, 0.2f, 20f), Range(r, 0.2f, 20f));
                return (center - half, center + half);
            }, Width, Height);
            Assert.True(bounded > 50, $"pose {pose}: too few boxes on screen to mean anything ({bounded})");
        }
    }
}
