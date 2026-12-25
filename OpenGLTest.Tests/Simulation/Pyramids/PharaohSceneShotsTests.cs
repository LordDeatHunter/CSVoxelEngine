using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Pyramids;

/// <summary>The scene of the pharaoh's rise in real pyramids, whichever way they face: its camera never enters a block and
/// nothing stands between it and what it shows.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PharaohSceneShotsTests
{
    // What a shot shows may stand in a cell of its own: the last of the way to it is not looked at
    private const float SubjectBlocks = 1.6f;

    private static IEnumerable<PyramidSite> Sites(int count)
    {
        for (var cx = -12; cx <= 12; cx++)
        for (var cz = -12; cz <= 12; cz++)
        {
            if (!PyramidPlacement.TryGetSite(cx, cz, out var site)) continue;
            yield return site;
            if (--count == 0) yield break;
        }
    }

    [Fact]
    public void Every_shot_has_a_clear_view_in_every_pyramid()
    {
        var (seed, profile) = (WorldSeed.Value, WorldSeed.Profile);
        try
        {
            TestContent.EnsureLoaded();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var seen = 0;
            foreach (var site in Sites(8))
            {
                seen++;
                foreach (var shot in PharaohSceneShots.Of(new BurialChamber(site), site.Features.ThroneFeet))
                    for (var t = 0f; t <= 1f; t += 0.25f)
                    {
                        var eye = Vector3.Lerp(shot.From, shot.To, t);
                        AssertClear(site, eye, shot.LookAt);
                        AssertClear(site, eye, shot.LookTo ?? shot.LookAt);
                    }
            }
            Assert.True(seen > 0, "no pyramid near the origin of the default seed");
        }
        finally
        {
            WorldSeed.Apply(seed, profile);
        }
    }

    private static void AssertClear(PyramidSite site, Vector3 eye, Vector3 subject)
    {
        var way = subject - eye;
        var length = MathF.Max(0f, way.Length() - SubjectBlocks);
        for (var d = 0f; d <= length; d += 0.1f)
        {
            var (x, y, z) = (eye + Vector3.Normalize(way) * d).BlockCell();
            var (u, v) = site.ToLocal(x, z);
            Assert.True(PyramidCells.CellAtLocal(site, u, y, v) == BlockType.Air,
                $"the view from {eye} to {subject} meets a block {d:0.0} in, entrance {site.Entrance}");
        }
    }
}
