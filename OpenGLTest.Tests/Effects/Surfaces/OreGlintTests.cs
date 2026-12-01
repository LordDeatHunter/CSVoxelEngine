using System.Collections.Generic;
using VoxelEngine.Effects.Surfaces;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// The ore glint (<see cref="OreGlint"/>, the twin of the term in test-fragment.glsl): only ore grains
/// sparkle, a sparkle steps dot, plus, plus without its center and goes dark, it is lit only a small share
/// of its cycle and once per cycle, and only sunlit, nearby ore shows it.
/// </summary>
public sealed class OreGlintTests
{
    private const float DaySun = 2f;

    [Fact]
    public void TheStoneAroundTheGrainsNeverSparkles()
    {
        Assert.False(OreGlint.IsGrain(0f));
        Assert.True(OreGlint.IsGrain(1f));
    }

    [Fact]
    public void ASparkleStepsDotPlusRingThenDark()
    {
        var frames = new List<int>();
        for (var c = 0f; c < 1f; c += 0.001f)
        {
            var f = OreGlint.Frame(c);
            if (frames.Count == 0 || frames[^1] != f) frames.Add(f);
        }

        Assert.Equal(new[] { 0, 1, 2, OreGlint.Dark }, frames);

        // The dot is the center alone, the plus lights center and arms, the ring only the arms
        Assert.True(OreGlint.Level(0, true) > 0f);
        Assert.Equal(0f, OreGlint.Level(0, false));
        Assert.True(OreGlint.Level(1, true) > 0f && OreGlint.Level(1, false) > 0f);
        Assert.Equal(0f, OreGlint.Level(2, true));
        Assert.True(OreGlint.Level(2, false) > 0f);
        Assert.Equal(0f, OreGlint.Level(OreGlint.Dark, true));
        Assert.Equal(0f, OreGlint.Level(OreGlint.Dark, false));

        // The plus is the peak, and the ring fades out dimmer than the arms it came from
        Assert.True(OreGlint.Level(1, true) >= OreGlint.Level(0, true));
        Assert.True(OreGlint.Level(2, false) < OreGlint.Level(1, false));
    }

    [Fact]
    public void ASparkleIsLitOnlyBrieflyOncePerCycle()
    {
        foreach (var periodHash in new[] { 0f, 0.4f, 1f })
        foreach (var phaseHash in new[] { 0f, 0.55f })
        {
            var period = SurfaceShadingConfig.OreGlintPeriodMinSeconds
                         + (SurfaceShadingConfig.OreGlintPeriodMaxSeconds - SurfaceShadingConfig.OreGlintPeriodMinSeconds) * periodHash;
            var lit = 0;
            var starts = 0;
            var wasLit = OreGlint.Frame(OreGlint.Cycle(0f, periodHash, phaseHash)) != OreGlint.Dark;
            const int samples = 20000;
            for (var i = 0; i < samples; i++)
            {
                var on = OreGlint.Frame(OreGlint.Cycle(i * 10f * period / samples, periodHash, phaseHash)) != OreGlint.Dark;
                if (on) lit++;
                if (on && !wasLit) starts++;
                wasLit = on;
            }

            Assert.InRange(starts, 9, 11);
            Assert.True(lit / (float)samples < 0.25f, $"lit for {lit / (float)samples} of the time");
        }
    }

    [Fact]
    public void NoSparkleInShadowAtNightFacingAwayOrFarOff()
    {
        Assert.True(OreGlint.Gate(1f, 1f, 0.6f, DaySun, 2f) > 0.99f);
        Assert.Equal(0f, OreGlint.Gate(0f, 1f, 0.6f, DaySun, 2f));
        Assert.Equal(0f, OreGlint.Gate(1f, 0.5f, 0.6f, DaySun, 2f));
        Assert.Equal(0f, OreGlint.Gate(1f, 1f, 0f, DaySun, 2f));
        Assert.Equal(0f, OreGlint.Gate(1f, 1f, 0.6f, 0f, 2f));
        Assert.Equal(0f, OreGlint.Gate(1f, 1f, 0.6f, DaySun, SurfaceShadingConfig.OreGlintFadeFarBlocks));
    }

    [Fact]
    public void TheSparkleFadesWithDistance()
    {
        var previous = OreGlint.Gate(1f, 1f, 0.6f, DaySun, 0f);
        for (var d = 0f; d <= SurfaceShadingConfig.OreGlintFadeFarBlocks * 1.5f; d += 0.25f)
        {
            var g = OreGlint.Gate(1f, 1f, 0.6f, DaySun, d);
            Assert.True(g <= previous, $"glint gate rose from {previous} to {g} at {d} blocks");
            previous = g;
        }
    }
}
