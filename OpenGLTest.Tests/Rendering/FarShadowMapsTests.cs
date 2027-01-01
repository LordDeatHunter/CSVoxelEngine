using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Rendering;

public class FarShadowMapsTests
{
    [Fact]
    public void A_map_is_shown_only_once_every_share_of_its_casters_was_drawn()
    {
        var maps = new FarShadowMaps();
        var drawnTo = new Dictionary<ShadowCascade, float>();
        var random = new Random(7);
        var (time, eye, yaw) = (150.0, new Vector3(0f, 80f, 0f), 0f);
        for (var frame = 0; frame < 2000; frame++)
        {
            // Uneven frames with the odd hitch, a walk, a turn, and now and then a teleport
            var dt = frame % 97 == 0 ? 0.25f : 0.002f + random.NextSingle() * 0.06f;
            time += dt;
            yaw += dt * (frame / 300 % 2);
            eye += new Vector3(frame % 500 == 499 ? 1000f : 5f * dt, 0f, 0f);
            maps.Update(eye, new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw)), time, dt, moonLit: false, seconds: 0.25f);

            foreach (var share in maps.Due)
            {
                Assert.Equal(share.Begins ? 0f : drawnTo[share.Map], share.From);
                drawnTo[share.Map] = share.To;
            }

            maps.MarkDrawn();
            Assert.Equal(1f, drawnTo[maps.Older]);
            Assert.Equal(1f, drawnTo[maps.Newer]);
        }
    }
}
