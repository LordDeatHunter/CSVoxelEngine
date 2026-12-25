using System;
using System.Collections.Generic;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Weather;

/// <summary>
/// The dynamic weather's rules: the seeded cycle is a pure, continuous function of the clock that draws every kind, a
/// forced kind holds and hands back, the mist drifts slowly in range and a held mist holds and hands back, what falls
/// follows the climate, the sky islands and hell see none, lightning only strikes in a storm, and the roof map stops
/// drops at the first cover.
/// </summary>
public sealed class WeatherTests
{
    private const int Seed = 1337;

    [Fact]
    public void TheCycleIsAPureFunctionOfSeedAndClock()
    {
        for (var t = 0.0; t < WeatherConfig.SpellSeconds * 20; t += 97.3)
            Assert.Equal(WeatherCycle.At(Seed, t), WeatherCycle.At(Seed, t));

        // Another seed draws another sequence of spells
        var differs = false;
        for (long spell = 0; spell < 40 && !differs; spell++)
            differs = WeatherCycle.Spell(Seed, spell) != WeatherCycle.Spell(Seed + 1, spell);
        Assert.True(differs);
    }

    [Fact]
    public void TheCycleNeverJumpsAndStaysInRange()
    {
        // Stepping the clock a second at a time over many spells, every part moves only a little each step
        var last = WeatherCycle.At(Seed, 0.0);
        var maxStep = 1.0 / WeatherConfig.TransitionSeconds * 2.0;
        for (var t = 1.0; t < WeatherConfig.SpellSeconds * 12; t += 1.0)
        {
            var now = WeatherCycle.At(Seed, t);
            foreach (var (a, b) in new[] { (last.Cloudiness, now.Cloudiness), (last.Precipitation, now.Precipitation), (last.Storm, now.Storm) })
            {
                Assert.InRange(b, 0f, 1f);
                Assert.True(MathF.Abs(a - b) <= maxStep, $"the weather jumped at {t}: {a} -> {b}");
            }
            last = now;
        }
    }

    [Fact]
    public void TheCycleDrawsEveryKindOfWeather()
    {
        var seen = new HashSet<WeatherKind>();
        for (long spell = 0; spell < 400; spell++)
            seen.Add(WeatherCycle.Spell(Seed, spell).Kind);
        Assert.Equal(Enum.GetValues<WeatherKind>().Length, seen.Count);
    }

    [Fact]
    public void OnlyRainAndStormsBringPrecipitationAndOnlyStormsLightning()
    {
        Assert.Equal(0f, WeatherState.Of(WeatherKind.Clear, 1f).Precipitation);
        Assert.Equal(0f, WeatherState.Of(WeatherKind.Overcast, 1f).Precipitation);
        Assert.True(WeatherState.Of(WeatherKind.Rain, 0.5f).Precipitation > 0f);
        Assert.Equal(0f, WeatherState.Of(WeatherKind.Rain, 1f).Storm);
        Assert.True(WeatherState.Of(WeatherKind.Storm, 0.5f).Storm > 0f);
        // An overcast covers more of the sky than a clear day, and rain more still
        Assert.True(WeatherState.Of(WeatherKind.Overcast, 0f).Cloudiness > WeatherState.Clear.Cloudiness);
        Assert.True(WeatherState.Of(WeatherKind.Rain, 0f).Cloudiness > WeatherState.Of(WeatherKind.Overcast, 0f).Cloudiness);
    }

    [Fact]
    public void AForcedKindHoldsForItsTimeThenHandsBackToTheCycle()
    {
        var clock = new WeatherClock(Seed);
        const double now = 5000.0;
        clock.Force(WeatherKind.Storm, 1f, now, 300.0);

        // The sky parts only: the mist drifts on its own beside them
        Assert.Equal(WeatherState.Of(WeatherKind.Storm, 1f), clock.At(now + 120.0) with { Mist = 0f });
        var after = now + 300.0 + WeatherConfig.TransitionSeconds + 1.0;
        Assert.Equal(WeatherCycle.At(Seed, after) with { Mist = MistCycle.At(Seed, after) }, clock.At(after));
        // Before the command nothing changed
        Assert.Equal(WeatherCycle.At(Seed, now - 1.0) with { Mist = MistCycle.At(Seed, now - 1.0) }, clock.At(now - 1.0));
    }

    [Fact]
    public void TheMistDriftsSlowlyInRangeWithCalmsAndThickSpells()
    {
        // A second's step moves the mist at most the steepest smoothstep slope over the transition plus the steepest
        // slope of the morning curve
        var maxStep = 1.5 / WeatherConfig.MistTransitionSeconds
                      + (1.0 - WeatherConfig.MistAfternoonShare) * 0.5 * Math.PI
                      / (SkyConfig.DayLengthSeconds * Math.Min(SkyConfig.DaylightShare, 1.0 - SkyConfig.DaylightShare));
        var last = MistCycle.At(Seed, 0.0);
        float lowest = 1f, highest = 0f;
        for (var t = 1.0; t < WeatherConfig.MistSpellSeconds * 60; t += 1.0)
        {
            var now = MistCycle.At(Seed, t);
            Assert.InRange(now, 0f, 1f);
            Assert.True(Math.Abs(now - last) <= maxStep + 1e-5, $"the mist jumped at {t}: {last} -> {now}");
            Assert.Equal(now, MistCycle.At(Seed, t));
            lowest = MathF.Min(lowest, now);
            highest = MathF.Max(highest, now);
            last = now;
        }
        // It has calm stretches and builds up into thick mist
        Assert.Equal(0f, lowest);
        Assert.True(highest > 0.5f, $"the mist never thickened past {highest}");
    }

    [Fact]
    public void TheMistDriftIsThickestInTheMorning()
    {
        // Over a day, the hour that leaves the most of the drift has the sun low and rising, and the one that leaves
        // the least has it sinking
        double best = 0, worst = 0;
        for (var t = 0.0; t < SkyConfig.DayLengthSeconds; t += 5.0)
        {
            if (MistCycle.MorningShare(t) > MistCycle.MorningShare(best)) best = t;
            if (MistCycle.MorningShare(t) < MistCycle.MorningShare(worst)) worst = t;
        }
        Assert.InRange(DayCycle.SunDirection(best).Y, 0f, 0.5f);
        Assert.True(DayCycle.SunDirection(best + 10.0).Y > DayCycle.SunDirection(best).Y, "the peak is not a morning");
        Assert.True(DayCycle.SunDirection(worst + 10.0).Y < DayCycle.SunDirection(worst).Y, "the low is not an evening");
    }

    [Fact]
    public void AHeldMistHoldsAtEveryHourUntilAutoHandsBackToTheDrift()
    {
        var clock = new WeatherClock(Seed);
        clock.ForceMist(0.8f);
        for (var t = 0.0; t < SkyConfig.DayLengthSeconds * 2; t += 333.0)
            Assert.Equal(0.8f, clock.At(t).Mist);

        clock.ForceMist(7f);
        Assert.Equal(1f, clock.At(0.0).Mist);

        clock.ForceMist(null);
        for (var t = 0.0; t < SkyConfig.DayLengthSeconds * 2; t += 333.0)
            Assert.Equal(MistCycle.At(Seed, t), clock.At(t).Mist);
    }

    [Fact]
    public void TheMistReachesTheGroundButNotTheSkyIslandsOrHell()
    {
        var misty = new WeatherState(WeatherConfig.ClearCloudiness, 0f, 0f, 1f);
        Assert.Equal(1f, LocalWeather.Resolve(misty, true, 0.5f, 0.5f, 1f).Mist);
        Assert.Equal(0f, LocalWeather.Resolve(misty, true, 0.5f, 0.5f, LocalWeather.Reach(1f, 0f)).Mist);
        Assert.Equal(0f, LocalWeather.Resolve(misty, true, 0.5f, 0.5f, LocalWeather.Reach(0f, 1f)).Mist);
    }

    [Fact]
    public void AMirroredStateIgnoresTheLocalCycleAndIsSanitized()
    {
        var clock = new WeatherClock(Seed);
        clock.Mirror(new WeatherState(float.NaN, 4f, -1f, float.PositiveInfinity));
        var state = clock.At(123.0);
        Assert.True(float.IsFinite(state.Cloudiness));
        Assert.InRange(state.Precipitation, 0f, 1f);
        Assert.InRange(state.Storm, 0f, 1f);
        Assert.InRange(state.Mist, 0f, 1f);
        Assert.Equal(state, clock.At(99999.0));
    }

    [Fact]
    public void WhatFallsFollowsTheClimate()
    {
        var storm = WeatherState.Of(WeatherKind.Storm, 1f);
        // Temperate: rain, never snow or dust
        var temperate = LocalWeather.Resolve(storm, true, 0.5f, 0.6f, 1f);
        Assert.True(temperate.Rain > 0.5f);
        Assert.Equal(0f, temperate.Snow);
        Assert.Equal(0f, temperate.Dust);
        // Fully cold: snow, never rain
        var cold = LocalWeather.Resolve(storm, true, 0f, 0.6f, 1f);
        Assert.True(cold.Snow > 0.5f);
        Assert.Equal(0f, cold.Rain);
        // Hot and dry: blown dust, never rain or snow
        var desert = LocalWeather.Resolve(storm, true, 1f, 0f, 1f);
        Assert.True(desert.Dust > 0.5f);
        Assert.Equal(0f, desert.Rain);
        Assert.Equal(0f, desert.Snow);
        // An unknown column reads as temperate
        Assert.Equal(temperate.Snow, LocalWeather.Resolve(storm, false, 0f, 0f, 1f).Snow);
    }

    [Fact]
    public void TheWeatherFadesOutTowardTheSkyIslandsAndIsGoneInHell()
    {
        Assert.Equal(1f, LocalWeather.Reach(0f, 0f));
        Assert.Equal(0f, LocalWeather.Reach(1f, 0f));
        Assert.Equal(0f, LocalWeather.Reach(0f, 1f));
        var last = 1f;
        for (var a = 0f; a <= 1f; a += 0.05f)
        {
            var reach = LocalWeather.Reach(a, 0f);
            Assert.True(reach <= last);
            last = reach;
        }

        Assert.Equal(LocalWeather.None, LocalWeather.Resolve(WeatherState.Of(WeatherKind.Storm, 1f), true, 0.5f, 0.5f, 0f));
    }

    [Fact]
    public void LightningStrikesOnlyInAStormAndAllClientsAgree()
    {
        var strikes = 0;
        for (var t = 0.0; t < 600.0; t += 0.05)
        {
            Assert.Equal(0f, Lightning.Flash(t, 0f));
            var flash = Lightning.Flash(t, 1f);
            Assert.InRange(flash, 0f, 1f);
            Assert.Equal(flash, Lightning.Flash(t, 1f));
            if (flash > 0.5f) strikes++;
        }
        Assert.True(strikes > 0, "a full storm never struck in ten minutes");
    }

    [Fact]
    public void TheRoofMapStopsDropsAtTheFirstCoverAndFallsToTheBottomInTheOpen()
    {
        var roof = new RoofMap(4);
        // A roof at y 10 over x 0, open air elsewhere
        roof.Rebuild(0, 0, 20, -20, (x, y, _) => x == 0 && y == 10);
        // Column (x, z) sits at Floors[(z - OriginZ) * Size + (x - OriginX)], the texture's layout
        Assert.Equal(11f, roof.Floors[(0 - roof.OriginZ) * roof.Size + (0 - roof.OriginX)]);
        Assert.Equal(-20f, roof.Floors[(0 - roof.OriginZ) * roof.Size + (1 - roof.OriginX)]);
    }
}
