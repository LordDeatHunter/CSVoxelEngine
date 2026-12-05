using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Effects;

/// <summary>
/// <see cref="PointLightCull"/>: a fire light is left out of a view's upload only when its range window is 0 at every
/// point that view can draw (inside GL's clip volume, or around the eye where the held item is drawn), so dropping it
/// changes no pixel; the TNT strobes, which have no range, are always kept, and the kept lights keep their order.
/// </summary>
public sealed class PointLightCullTests
{
    private const float Range = 8f;

    private static Matrix4x4 CameraViewProj(Vector3 eye, Vector3 forward) =>
        Matrix4x4.CreateLookAt(eye, eye + forward, Vector3.UnitY)
        * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2.5f, 16f / 9f, Camera.NearPlane, 300f);

    [Fact]
    public void ADroppedFireReachesNoPointTheViewCanDraw()
    {
        var random = new Random(11);
        var dropped = 0;
        var kept = 0;
        for (var view = 0; view < 40; view++)
        {
            var eye = new Vector3(random.NextSingle() * 100f, 60f + random.NextSingle() * 20f, random.NextSingle() * 100f);
            var forward = Vector3.Normalize(new Vector3(random.NextSingle() - 0.5f, (random.NextSingle() - 0.5f) * 0.8f,
                random.NextSingle() - 0.5f));
            var viewProj = CameraViewProj(eye, forward);
            Matrix4x4.Invert(viewProj, out var inverse);
            var frustum = new Frustum(viewProj);

            var lights = new Vector3[LightingConfig.MaxPointLights];
            var colors = new Vector3[LightingConfig.MaxPointLights];
            for (var i = 0; i < lights.Length; i++)
            {
                lights[i] = eye + new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f,
                    random.NextSingle() - 0.5f) * 80f;
                colors[i] = new Vector3(i + 1);
            }
            var keptLights = new Vector3[lights.Length];
            var keptColors = new Vector3[lights.Length];
            var count = PointLightCull.Compact(lights, colors, lights.Length, 0, Range, frustum, eye, keptLights,
                keptColors, out _);
            kept += count;

            for (var i = 0; i < lights.Length; i++)
            {
                if (Array.IndexOf(keptColors, colors[i], 0, count) >= 0) continue;
                dropped++;
                // Points GL draws: inside the clip volume, depth from GL's near clip (z = -w) to the far plane
                for (var s = 0; s < 4000; s++)
                {
                    var ndc = new Vector4(random.NextSingle() * 2f - 1f, random.NextSingle() * 2f - 1f,
                        random.NextSingle() * 2f - 1f, 1f);
                    var world = Vector4.Transform(ndc, inverse);
                    var point = new Vector3(world.X, world.Y, world.Z) / world.W;
                    Assert.True(Vector3.Distance(point, lights[i]) >= Range, $"dropped light {i} reaches {point}");
                }
                // And everything within a couple of blocks of the eye (the first-person hand and held item)
                Assert.True(Vector3.Distance(eye, lights[i]) >= Range + 2f);
            }
        }
        // Not vacuous: plenty of lights on both sides
        Assert.True(dropped > 50 && kept > 50, $"dropped {dropped}, kept {kept}");
    }

    [Fact]
    public void TntStrobesAreAlwaysKeptAndTheKeptLightsKeepTheirOrder()
    {
        var eye = new Vector3(0f, 70f, 0f);
        var frustum = new Frustum(CameraViewProj(eye, -Vector3.UnitZ));
        // Two strobes behind the eye and far off, then fires: ahead, behind, ahead, far off to the side
        Vector3[] lights =
        [
            eye + new Vector3(0f, 0f, 200f), eye + new Vector3(0f, 0f, 30f),
            eye + new Vector3(0f, 0f, -20f), eye + new Vector3(0f, 0f, 60f), eye + new Vector3(3f, 0f, -40f),
            eye + new Vector3(500f, 0f, 0f),
        ];
        Vector3[] colors = [new(1), new(2), new(3), new(4), new(5), new(6)];
        var keptLights = new Vector3[8];
        var keptColors = new Vector3[8];
        keptLights.AsSpan().Fill(new Vector3(9f));

        var count = PointLightCull.Compact(lights, colors, lights.Length, 2, Range, frustum, eye, keptLights,
            keptColors, out var fireStart);

        Assert.Equal([new(1), new(2), new(3), new(5)], keptColors[..count]);
        Assert.Equal(2, fireStart);
        // The unused slots are cleared, never left holding a stale light
        Assert.All(keptLights[count..], p => Assert.Equal(Vector3.Zero, p));
    }

    [Fact]
    public void AFireBehindTheEyeButWithinReachOfItIsKept()
    {
        var eye = new Vector3(0f, 70f, 0f);
        var frustum = new Frustum(CameraViewProj(eye, -Vector3.UnitZ));
        Vector3[] lights = [eye + new Vector3(0f, 0f, Range + 1f)];
        Vector3[] colors = [Vector3.One];
        var keptLights = new Vector3[1];
        var keptColors = new Vector3[1];

        Assert.Equal(1, PointLightCull.Compact(lights, colors, 1, 0, Range, frustum, eye, keptLights, keptColors, out _));
    }

    [Fact]
    public void FiresWithoutARangeWindowAreAllKept()
    {
        var eye = new Vector3(0f, 70f, 0f);
        var frustum = new Frustum(CameraViewProj(eye, -Vector3.UnitZ));
        Vector3[] lights = [eye + new Vector3(0f, 0f, 300f), eye + new Vector3(400f, 0f, 0f)];
        Vector3[] colors = [Vector3.One, Vector3.UnitX];
        var keptLights = new Vector3[2];
        var keptColors = new Vector3[2];

        Assert.Equal(2, PointLightCull.Compact(lights, colors, 2, 0, 0f, frustum, eye, keptLights, keptColors, out _));
    }
}
