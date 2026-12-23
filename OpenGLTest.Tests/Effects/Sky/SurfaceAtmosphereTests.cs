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
/// dark), the mist is clear right at the eye, grows with distance, thins upward and never takes a whole pixel, a biome's
/// ground mist leaves a valley seen from a hill no mistier than level ground while the weather's fills it, and the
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
        Assert.True(up < level);
        // A pooling (weather) mist fills the valley below a peak
        var pooling = Thick with { PoolShare = 1f };
        Assert.True(Mist.Amount(200f, 40f, -0.6f, pooling) > Mist.Amount(200f, 40f, 0f, pooling));
        // A ray far above the base sees less of it than one on the ground
        Assert.True(Mist.Amount(200f, 80f, 0f, Thick) < level);
    }

    // A ray from an eye standing on a hill (the mist's base under it) down to a valley floor drop blocks lower,
    // distance blocks away
    private static float DownIntoValley(float distance, float drop, in MistParams p)
    {
        const float eyeHeight = 1.6f;
        var dirY = -(drop + eyeHeight) / MathF.Sqrt(distance * distance + (drop + eyeHeight) * (drop + eyeHeight));
        return Mist.Amount(distance, p.BaseY + eyeHeight, dirY, p);
    }

    [Fact]
    public void ABiomeGroundMistDoesNotThickenAValleySeenFromAHill()
    {
        foreach (var biome in new[]
                 {
                     AtmosphereConfig.Forest, AtmosphereConfig.Steppe, AtmosphereConfig.Savanna, AtmosphereConfig.Taiga,
                     AtmosphereConfig.Jungle, AtmosphereConfig.Swamp, AtmosphereConfig.Charred,
                 })
        {
            var mist = new MistParams(biome.MistDensity, biome.MistHeightBlocks, 80f, Vector3.One,
                AtmosphereConfig.MistMaxAmount);
            for (var distance = 60f; distance <= 600f; distance += 60f)
            for (var drop = 5f; drop <= 60f; drop += 5f)
            {
                // No mistier than ground at the eye's own level the same distance away
                var level = Mist.Amount(distance, mist.BaseY + 1.6f, 0f, mist);
                Assert.True(DownIntoValley(distance, drop, mist) <= level + 1e-4f);
            }
        }

        // A faint ground mist leaves a valley a few hundred blocks off clearly visible
        var faint = new MistParams(0.004f, 8f, 80f, Vector3.One, AtmosphereConfig.MistMaxAmount);
        Assert.True(DownIntoValley(300f, 25f, faint) < 0.3f);
        // ... and it is still there on the level ground at the eye
        Assert.True(Mist.Amount(300f, faint.BaseY + 1.6f, 0f, faint) > 0.3f);
    }

    [Fact]
    public void MistWeatherStillFillsAValleySeenFromAHill()
    {
        var biomeOnly = new MistParams(0.004f, 8f, 80f, Vector3.One, AtmosphereConfig.MistMaxAmount);
        var weather = biomeOnly with { PoolShare = 1f };
        // The pooling mist grows below its base: the valley is mistier than the level ground, and than the same
        // density hugging the ground
        Assert.True(DownIntoValley(300f, 25f, weather) > Mist.Amount(300f, weather.BaseY + 1.6f, 0f, weather));
        Assert.True(DownIntoValley(300f, 25f, weather) > DownIntoValley(300f, 25f, biomeOnly));
    }

    [Fact]
    public void OnlyTheWeathersMistPools()
    {
        var air = new EyeAtmosphere();
        var mist = new WeatherState(0f, 0f, 0f, 1f);
        air.Update(100f, 0.0, Biome.Forest, mist, true, 0.5f, 0.5f, 0f, 0f, 1f, 64f, 0f);
        Assert.True(air.MistFor(Vector3.One, 1f).PoolShare > 0.5f);
        air.Update(100f, 0.0, Biome.Forest, default, true, 0.5f, 0.5f, 0f, 0f, 1f, 64f, 0f);
        var clear = air.MistFor(Vector3.One, 1f);
        Assert.True(clear.Visible);
        Assert.True(clear.PoolShare < 1e-3f);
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
