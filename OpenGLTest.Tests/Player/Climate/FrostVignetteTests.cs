using System.Collections.Generic;
using VoxelEngine.Player.Climate;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>
/// What the frost crystals show (<see cref="FrostVignette"/>): nothing until a quarter of the gauge, then growing slowly
/// at first and faster toward full; a gauge arriving in wire steps shows smoothly; a warming player's crystals recede
/// frame by frame and never vanish at once; a cold hit flashes them and the flash fades; and a frostburned body with no
/// cold around shows them faintly.
/// </summary>
public sealed class FrostVignetteTests
{
    private const float Dt = 1f / 60f;

    public FrostVignetteTests() => TestContent.EnsureLoaded();

    // The intensity after settling on a constant gauge
    private static float Settled(float gauge)
    {
        var frost = new FrostVignette();
        for (var i = 0; i < 600; i++)
            frost.Update(Dt, gauge, 0, frostburned: false);
        return frost.Intensity;
    }

    [Fact]
    public void TheCrystalsStartAtAQuarterAndGrowSlowlyFirstThenFaster()
    {
        Assert.Equal(0f, Settled(ClimateConfig.FrostVisibleFrom * 0.9f));
        Assert.True(Settled(ClimateConfig.FrostVisibleFrom + 0.05f) > 0f);

        // Growth per gauge slice rises toward full: slow at first, faster near the end
        var a = Settled(0.4f) - Settled(0.3f);
        var b = Settled(1f) - Settled(0.9f);
        Assert.True(b > a);
        Assert.True(Settled(1f) > Settled(ClimateConfig.HurtThreshold));
        Assert.True(Settled(ClimateConfig.HurtThreshold) > Settled(0.5f));
    }

    [Fact]
    public void AGaugeInWireStepsShowsSmoothly()
    {
        var frost = new FrostVignette();
        for (var i = 0; i < 300; i++)
            frost.Update(Dt, 0.6f, 0, frostburned: false);
        var before = frost.Intensity;

        // One wire step up: the intensity climbs over several frames, not in one jump
        var seen = new List<float>();
        for (var i = 0; i < 30; i++)
        {
            frost.Update(Dt, 0.6f + 1f / ClimateConfig.NetSteps, 0, frostburned: false);
            seen.Add(frost.Intensity);
        }
        var after = Settled(0.6f + 1f / ClimateConfig.NetSteps);
        Assert.True(seen[0] > before && seen[0] < after);
        Assert.Contains(seen, v => v > seen[0] && v < after);
    }

    [Fact]
    public void AWarmingPlayersCrystalsRecedeAndNeverVanishAtOnce()
    {
        var frost = new FrostVignette();
        for (var i = 0; i < 600; i++)
            frost.Update(Dt, 1f, 0, frostburned: false);
        var full = frost.Intensity;

        // The gauge drops to nothing at once (a respawn): the crystals still melt back over many frames
        var frames = 0;
        var last = full;
        while (frost.Intensity > 0f && frames < 6000)
        {
            frost.Update(Dt, 0f, 0, frostburned: false);
            Assert.True(frost.Intensity <= last);
            last = frost.Intensity;
            frames++;
        }
        Assert.Equal(0f, frost.Intensity);
        Assert.True(frames * Dt > 1f, $"the crystals melted in {frames * Dt:0.00}s");

        // A gauge thawing by a fire is followed down, never ahead of it
        var thawing = new FrostVignette();
        for (var i = 0; i < 600; i++)
            thawing.Update(Dt, 1f, 0, frostburned: false);
        var gauge = 1f;
        while (gauge > 0f)
        {
            gauge -= Dt / ClimateConfig.ColdWarmSeconds;
            var before = thawing.Intensity;
            thawing.Update(Dt, System.Math.Max(0f, gauge), 0, frostburned: false);
            Assert.True(thawing.Intensity <= before);
        }
    }

    [Fact]
    public void AColdHitFlashesTheCrystalsAndTheFlashFades()
    {
        var frost = new FrostVignette();
        frost.Update(Dt, 0.8f, 5, frostburned: false);
        // The first frame only learns the count
        Assert.Equal(0f, frost.Flash);

        frost.Update(Dt, 0.8f, 6, frostburned: false);
        Assert.Equal(1f, frost.Flash);
        var t = 0f;
        while (frost.Flash > 0f && t < 5f)
        {
            frost.Update(Dt, 0.8f, 6, frostburned: false);
            t += Dt;
        }
        Assert.Equal(0f, frost.Flash);
        Assert.InRange(t, ClimateConfig.FrostFlashSeconds * 0.8f, ClimateConfig.FrostFlashSeconds * 1.2f);
    }

    [Fact]
    public void AFrostburnedBodyShowsTheCrystalsFaintlyWithNoColdAround()
    {
        var frost = new FrostVignette();
        for (var i = 0; i < 600; i++)
            frost.Update(Dt, 0f, 0, frostburned: true);
        Assert.True(frost.Intensity > 0f);
        Assert.True(frost.Intensity < Settled(ClimateConfig.HurtThreshold));
    }
}
