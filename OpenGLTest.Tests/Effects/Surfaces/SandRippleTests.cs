using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// The sand wind ripples (<see cref="SandRipple"/>, the twin of the term in test-fragment.glsl):
/// stripes across the wind, each a long windward rise and a short lee, snapped to the texel grid,
/// lit by the sun on their tilted sides, faded with distance and only on the flagged tiles' tops.
/// </summary>
public sealed class SandRippleTests
{
    private static readonly Vector2 Wind = Vector2.Normalize(SurfaceShadingConfig.SandRippleWind);
    private static readonly Vector2 Across = new(-Wind.Y, Wind.X);

    public SandRippleTests() => TestContent.EnsureLoaded();

    [Fact]
    public void OnlyTheFlaggedTilesUpFacesRipple()
    {
        Assert.True(SandRipple.Applies(rippleTile: true, upFace: true, swaying: false));
        Assert.False(SandRipple.Applies(rippleTile: false, upFace: true, swaying: false));
        Assert.False(SandRipple.Applies(rippleTile: true, upFace: false, swaying: false));
        Assert.False(SandRipple.Applies(rippleTile: true, upFace: true, swaying: true));
    }

    [Fact]
    public void TheShaderGetsEveryFlaggedTopTileAndNothingElse()
    {
        var layers = SandRipple.Layers(BlockType.Types.Values);
        var slots = new[] { layers.X, layers.Y, layers.Z, layers.W };
        var flagged = BlockType.Types.Values.Where(b => b.WindRipples).Select(b => (float)b.Top).Distinct().ToArray();
        Assert.NotEmpty(flagged);
        Assert.Equal(flagged.Order(), slots.Where(s => s >= 0f).Order());
        Assert.All(slots.Where(s => s < 0f), s => Assert.Equal(-1f, s));
    }

    [Fact]
    public void TheRipplesRunOnOverWhatTheSandLaysOnItsNeighbors()
    {
        var blocks = BlockType.Types.Values;
        var (layers, reach) = (SandRipple.Layers(blocks), SandRipple.Reach(blocks));
        var rippled = Enumerable.Range(0, TextureAtlas.LayerCount)
            .Where(tile => Enumerable.Range(0, SandRipple.MaxLayers).Any(i => MathF.Abs(tile - layers[i]) < reach[i])).ToHashSet();
        var expected = blocks.Where(b => b.WindRipples).SelectMany(b => b.SpreadTiles.Append(b.Top)).Select(t => (int)t).ToHashSet();
        Assert.Equal(expected.Order(), rippled.Order());
    }

    [Fact]
    public void ARippleRisesSlowlyAndDropsSteeply()
    {
        // Height is 0 in a trough and 1 on a crest; the windward rise covers more of the wavelength than the lee
        Assert.Equal(0f, SandRipple.Height(0f));
        Assert.Equal(1f, SandRipple.Height(SurfaceShadingConfig.SandRippleStossShare), 4);
        var rise = Enumerable.Range(0, 1000).Count(i => SandRipple.Height((i + 0.5f) / 1000f) is var h
            && SandRipple.Height((i + 1.5f) / 1000f) > h);
        Assert.True(rise > 500, $"the windward rise spans only {rise} of 1000 steps");
    }

    [Fact]
    public void TheStripesLieAcrossTheWind()
    {
        // Along the wind the phase sweeps through whole ripples; across it, over the same distance, it hardly moves
        var origin = new Vector2(1234.5f, -876.25f);
        float Spread(Vector2 dir)
        {
            var phases = Enumerable.Range(0, 40).Select(i => SandRipple.Phase(origin + dir * (i * 0.05f))).ToArray();
            return phases.Zip(phases.Skip(1), (a, b) => MathF.Min(MathF.Abs(b - a), 1f - MathF.Abs(b - a))).Sum();
        }
        Assert.True(Spread(Wind) > 4f * Spread(Across), $"along {Spread(Wind)} vs across {Spread(Across)}");
    }

    [Fact]
    public void TheStripesStepInWholeTexels()
    {
        var texel = 1f / SandRipple.Texels;
        for (var i = 0; i < 50; i++)
        {
            var corner = new Vector2(-73f + i * 3.17f * texel * 7f, 41f + i * 5f * texel);
            corner = new Vector2(MathF.Floor(corner.X * SandRipple.Texels), MathF.Floor(corner.Y * SandRipple.Texels)) * texel;
            var sun = Vector3.Normalize(new Vector3(-0.8f, 0.3f, -0.6f));
            var a = SandRipple.Shade(corner + new Vector2(0.1f, 0.1f) * texel, sun, 1f);
            var b = SandRipple.Shade(corner + new Vector2(0.9f, 0.85f) * texel, sun, 1f);
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void ALowSunUpwindLightsTheWindwardSidesAndShadesTheLee()
    {
        var sun = Vector3.Normalize(new Vector3(-Wind.X, 0.25f, -Wind.Y));
        float windward = 0f, lee = 0f;
        for (var s = 0f; s < 40f; s += 1f / SandRipple.Texels)
        {
            var p = new Vector2(500f, 300f) + Wind * s;
            var phase = SandRipple.Phase(SandRipple.Snap(p));
            var shade = SandRipple.Shade(p, sun, 1f);
            if (phase > 0.2f && phase < SurfaceShadingConfig.SandRippleStossShare - 0.05f) windward += shade;
            if (phase > SurfaceShadingConfig.SandRippleStossShare + 0.05f && phase < 0.95f) lee += shade;
        }
        Assert.True(windward > 0f && lee < 0f, $"windward {windward}, lee {lee}");
    }

    [Fact]
    public void WithoutTheSunOnlyTheFaintCrestTermIsLeft()
    {
        var sun = Vector3.Normalize(new Vector3(-Wind.X, 0.25f, -Wind.Y));
        var bound = SurfaceShadingConfig.SandRippleStrength * SurfaceShadingConfig.SandRippleAmbientShare + 1e-5f;
        var sunlitMax = 0f;
        for (var x = 0f; x < 20f; x += 0.11f)
        for (var z = 0f; z < 6f; z += 0.53f)
        {
            Assert.InRange(SandRipple.Shade(new Vector2(x, z), sun, 0f), -bound, bound);
            sunlitMax = MathF.Max(sunlitMax, MathF.Abs(SandRipple.Shade(new Vector2(x, z), sun, 1f)));
        }
        Assert.True(sunlitMax > bound, "the sun adds nothing to the ripples");
    }

    [Fact]
    public void TheRipplesFadeOutWithDistance()
    {
        Assert.Equal(1f, SandRipple.Fade(0f));
        Assert.Equal(0f, SandRipple.Fade(SurfaceShadingConfig.SandRippleFadeFarBlocks));
        var last = 1f;
        for (var d = 0f; d <= SurfaceShadingConfig.SandRippleFadeFarBlocks + 10f; d += 2f)
        {
            var f = SandRipple.Fade(d);
            Assert.True(f <= last);
            last = f;
        }
    }
}
