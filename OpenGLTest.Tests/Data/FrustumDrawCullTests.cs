using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Data;

/// <summary>
/// <see cref="Frustum.MayDraw"/>, the entity draw cull of the mob passes and the near shadow casters: a model's mesh
/// box is rejected only when no point of it can rasterize. GL keeps a clip point when -w &lt;= x, y, z &lt;= w, so a box
/// with any corner inside that volume must always pass (also between the near plane the System.Numerics projection
/// puts at z = 0 and GL's z = -w), under any rotation, uneven scale or mirror; one wholly off to a side, behind the
/// eye or past the far plane is skipped.
/// </summary>
public sealed class FrustumDrawCullTests
{
    private static Matrix4x4 CameraViewProj(Vector3 eye, Vector3 forward) =>
        Matrix4x4.CreateLookAt(eye, eye + forward, Vector3.UnitY)
        * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2.5f, 16f / 9f, Camera.NearPlane, 300f);

    private static Matrix4x4 LightViewProj(Vector3 center) =>
        Matrix4x4.CreateLookAt(center + new Vector3(30f, 60f, 20f), center, Vector3.UnitY)
        * Matrix4x4.CreateOrthographic(64f, 64f, 40f, 100f);

    private static bool AnyCornerClipsIn(in Matrix4x4 model, Vector3 min, Vector3 max, in Matrix4x4 viewProj)
    {
        for (var c = 0; c < 8; c++)
        {
            var local = new Vector3((c & 1) == 0 ? min.X : max.X, (c & 2) == 0 ? min.Y : max.Y,
                (c & 4) == 0 ? min.Z : max.Z);
            var clip = Vector4.Transform(Vector3.Transform(local, model), viewProj);
            if (clip.W > 0f && MathF.Abs(clip.X) <= clip.W && MathF.Abs(clip.Y) <= clip.W && MathF.Abs(clip.Z) <= clip.W)
                return true;
        }
        return false;
    }

    private static Matrix4x4 RandomModel(Random random, Vector3 around, float spread)
    {
        var axis = Vector3.Normalize(new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f,
            random.NextSingle() - 0.5f) + new Vector3(1e-3f));
        var scale = new Vector3(0.2f + random.NextSingle() * 2f, 0.2f + random.NextSingle() * 2f,
            0.2f + random.NextSingle() * 2f);
        // Now and then a mirrored model, as the water reflection draws them
        if (random.Next(4) == 0) scale.X = -scale.X;
        var offset = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f)
                     * spread;
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromAxisAngle(axis, random.NextSingle() * MathF.Tau)
               * Matrix4x4.CreateTranslation(around + offset);
    }

    [Fact]
    public void ABoxWithAnyCornerInsideTheGlClipVolumeIsNeverSkipped()
    {
        var random = new Random(7);
        var eye = new Vector3(3f, 70f, -5f);
        var views = new[]
        {
            CameraViewProj(eye, Vector3.Normalize(new Vector3(1f, -0.3f, 0.4f))),
            CameraViewProj(eye, -Vector3.UnitZ),
            LightViewProj(eye),
        };
        var kept = 0;
        var skipped = 0;
        foreach (var viewProj in views)
        {
            var frustum = new Frustum(viewProj);
            for (var i = 0; i < 20000; i++)
            {
                // Mostly near the eye, where the near-plane slab and the steep sides are
                var model = RandomModel(random, eye, i % 2 == 0 ? 4f : 120f);
                var min = new Vector3(-random.NextSingle(), -random.NextSingle(), -random.NextSingle());
                var max = min + new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 1.5f;
                var mayDraw = frustum.MayDraw(model, min, max);
                if (AnyCornerClipsIn(model, min, max, viewProj))
                    Assert.True(mayDraw, $"skipped a box with a corner on screen (model {model}, box {min}..{max})");
                if (mayDraw) kept++;
                else skipped++;
            }
        }
        // The cull is not vacuous: plenty of boxes on both sides of it
        Assert.True(kept > 1000 && skipped > 1000, $"kept {kept}, skipped {skipped}");
    }

    [Fact]
    public void ABoxBehindTheEyeBeyondTheFarPlaneOrOffToASideIsSkipped()
    {
        var eye = new Vector3(0f, 70f, 0f);
        var viewProj = CameraViewProj(eye, -Vector3.UnitZ);
        var frustum = new Frustum(viewProj);
        var min = new Vector3(-0.5f);
        var max = new Vector3(0.5f);

        Assert.True(frustum.MayDraw(Matrix4x4.CreateTranslation(eye + new Vector3(0f, 0f, -10f)), min, max));
        Assert.False(frustum.MayDraw(Matrix4x4.CreateTranslation(eye + new Vector3(0f, 0f, 10f)), min, max));
        Assert.False(frustum.MayDraw(Matrix4x4.CreateTranslation(eye + new Vector3(0f, 0f, -400f)), min, max));
        Assert.False(frustum.MayDraw(Matrix4x4.CreateTranslation(eye + new Vector3(60f, 0f, -10f)), min, max));
        // A part so close it lies between GL's near clip and the projection's z = 0 plane still draws
        Assert.True(frustum.MayDraw(Matrix4x4.CreateTranslation(eye + new Vector3(0f, 0f, -0.15f)),
            new Vector3(-0.01f), new Vector3(0.01f)));
    }
}
