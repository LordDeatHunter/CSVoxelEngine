using System;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Particles;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Effects.Sky;

/// <summary>
/// The surface air's rules: every biome has an air of its own, a hue shift keeps the color's brightness (so night stays
/// dark), the mist is clear right at the eye, grows with distance, thins upward and never takes a whole pixel, and the
/// open air at the eye fades the biome's mist and the weather away indoors and above the clouds.
/// </summary>
public sealed class SurfaceAtmosphereTests
{
    [Fact]
    public void EveryBiomeHasAnAirOfItsOwn()
    {
        foreach (var biome in Enum.GetValues<Biome>())
            Assert.NotEqual(SurfaceAtmosphere.Neutral, SurfaceClimate.Target(biome));
        // Out of the open surface air the target is neutral
        Assert.Equal(SurfaceAtmosphere.Neutral, SurfaceClimate.Target(Biome.Charred, 0f));
    }

    [Fact]
    public void AHueShiftKeepsTheColorsBrightness()
    {
        var sky = new Vector3(0.3f, 0.5f, 0.8f);
        var shifted = SurfaceAtmosphere.TowardHue(sky, new Vector3(0.9f, 0.7f, 0.4f), 1f);
        Assert.Equal(SurfaceAtmosphere.Luma(sky), SurfaceAtmosphere.Luma(shifted), 3);
        Assert.Equal(Vector3.Zero, SurfaceAtmosphere.TowardHue(Vector3.Zero, Vector3.One, 1f));
        Assert.Equal(sky, SurfaceAtmosphere.TowardHue(sky, Vector3.One, 0f));
    }

    [Fact]
    public void TheEasedAirConvergesOnItsTarget()
    {
        var air = SurfaceAtmosphere.Neutral;
        var target = SurfaceClimate.Target(Biome.Jungle);
        for (var i = 0; i < 2000; i++)
            air = SurfaceClimate.Ease(air, target, 0.05f);
        Assert.Equal(target.FogFarBlocks, air.FogFarBlocks, 1);
        Assert.Equal(target.MistDensity, air.MistDensity, 4);
    }

    private static readonly MistParams Thick = new(0.02f, 10f, 0f, Vector3.One, 0.9f);

    [Fact]
    public void TheMistIsClearAtTheEyeGrowsWithDistanceAndNeverTakesAWholePixel()
    {
        Assert.Equal(0f, Mist.Amount(AtmosphereConfig.MistStartBlocks * 0.5f, 2f, 0f, Thick));
        var last = 0f;
        for (var d = 2f; d < 2000f; d *= 1.5f)
        {
            var amount = Mist.Amount(d, 2f, 0f, Thick);
            Assert.True(amount >= last);
            Assert.True(amount <= Thick.MaxAmount);
            last = amount;
        }
        Assert.Equal(0f, Mist.Amount(500f, 2f, 0f, MistParams.None));
    }

    [Fact]
    public void TheMistThinsUpwardAndLiesInTheValleysBelow()
    {
        var level = Mist.Amount(200f, 2f, 0f, Thick);
        var up = Mist.Amount(200f, 2f, 0.6f, Thick);
        var down = Mist.Amount(200f, 40f, -0.6f, Thick);
        Assert.True(up < level);
        Assert.True(down > Mist.Amount(200f, 40f, 0f, Thick));
        // A ray far above the base sees less of it than one on the ground
        Assert.True(Mist.Amount(200f, 80f, 0f, Thick) < level);
    }

    [Fact]
    public void IndoorsAndAboveTheCloudsTheMistAndTheWeatherFadeAway()
    {
        var storm = WeatherState.Of(WeatherKind.Storm, 1f);
        var outdoors = new EyeAtmosphere();
        var indoors = new EyeAtmosphere();
        var aloft = new EyeAtmosphere();
        for (var i = 0; i < 400; i++)
        {
            outdoors.Update(0.05f, i * 0.05, Biome.Forest, storm, true, 0.5f, 0.6f, 0f, 0f, 1f, 10f, 0f);
            indoors.Update(0.05f, i * 0.05, Biome.Forest, storm, true, 0.5f, 0.6f, 0f, 0f, 0f, 10f, 0f);
            aloft.Update(0.05f, i * 0.05, Biome.Forest, storm, true, 0.5f, 0.6f, 1f, 0f, 1f, 10f, 0f);
        }

        Assert.True(outdoors.MistFor(Vector3.One, 1f).Visible);
        Assert.True(outdoors.Weather.Rain > 0.5f);
        Assert.True(outdoors.SunShare < 1f);
        Assert.False(indoors.MistFor(Vector3.One, 1f).Visible);
        Assert.True(aloft.Weather.Precipitation < 0.01f);
        Assert.False(aloft.MistFor(Vector3.One, 1f).Visible);
        // Under water (fade 0) there is no mist either
        Assert.False(outdoors.MistFor(Vector3.One, 0f).Visible);
    }

    [Fact]
    public void PollenAndDustDriftOnlyByDayAndAshAtEveryHour()
    {
        Assert.Equal(FireParticleKind.Pollen, SurfaceClimate.Motes(Biome.Forest, day: true).Kind);
        Assert.Null(SurfaceClimate.Motes(Biome.Forest, day: false).Kind);
        Assert.Equal(FireParticleKind.Dust, SurfaceClimate.Motes(Biome.Desert, day: true).Kind);
        Assert.Null(SurfaceClimate.Motes(Biome.Desert, day: false).Kind);
        Assert.Equal(FireParticleKind.Ash, SurfaceClimate.Motes(Biome.Charred, day: false).Kind);
        Assert.Null(SurfaceClimate.Motes(Biome.Ocean, day: true).Kind);
    }

    [Fact]
    public void AnOvercastGraysTheSkyWithoutLightingTheNight()
    {
        var air = new EyeAtmosphere();
        for (var i = 0; i < 400; i++)
            air.Update(0.05f, 0.0, Biome.Forest, WeatherState.Of(WeatherKind.Overcast, 0f), true, 0.5f, 0.5f, 0f, 0f, 1f,
                null, 0f);
        var day = new SkyPalette(new Vector3(0.25f, 0.45f, 0.85f), new Vector3(0.5f, 0.7f, 0.9f), Vector3.Zero);
        var gray = air.ApplyPalette(day);
        // Less blue, and no brighter
        Assert.True(gray.Zenith.Z - gray.Zenith.X < day.Zenith.Z - day.Zenith.X);
        Assert.True(SurfaceAtmosphere.Luma(gray.Horizon) <= SurfaceAtmosphere.Luma(day.Horizon) + 1e-4f);
        var night = new SkyPalette(Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Assert.Equal(Vector3.Zero, air.ApplyPalette(night).Horizon);
    }
}
