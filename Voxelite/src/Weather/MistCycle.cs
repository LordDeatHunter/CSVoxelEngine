using System;
using VoxelEngine.Effects.Sky;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Weather;

/// <summary>
/// The mist weather's drift as a pure function of the world seed and the lighting clock, GL-free, the way
/// <see cref="WeatherCycle"/> draws the rain: time is cut into spells of <see cref="WeatherConfig.MistSpellSeconds"/>,
/// most of them calm and the rest drawing a strength, and the first <see cref="WeatherConfig.MistTransitionSeconds"/>
/// of a spell build up or clear from the last one, so the mist rolls in and lifts over minutes and never jumps. The
/// drift favors the morning (<see cref="MorningShare"/>). Being a function of the clock it needs no saving.
/// </summary>
public static class MistCycle
{
    // Salts the spell hash away from the rain's and every worldgen hash of the same seed
    private const int Salt = 0x3157;

    /// <summary>The strength (0..1) mist spell number <paramref name="spell"/> settles at under
    /// <paramref name="seed"/>: 0 for a calm spell.</summary>
    public static float Spell(int seed, long spell)
    {
        var h = SplitMix64.Hash((int)spell, (int)(spell >> 32), seed ^ Salt);
        if (SplitMix64.Unit(h, 0) < WeatherConfig.MistCalmChance) return 0f;
        var u = MathF.Pow(SplitMix64.Unit(h, 1), WeatherConfig.MistStrengthPower);
        return MathUtils.Lerp(WeatherConfig.MistMinSpellStrength, 1f, u);
    }

    /// <summary>The mist spell the clock <paramref name="time"/> falls in.</summary>
    public static long SpellAt(double time) => (long)Math.Floor(time / WeatherConfig.MistSpellSeconds);

    /// <summary>The share of the drift the hour leaves: 1 a little after sunrise
    /// (<see cref="WeatherConfig.MistPeakAfterSunrise"/>), easing down to <see cref="WeatherConfig.MistAfternoonShare"/>
    /// half a day later and back, so a mist spell lies thickest at dawn and thins through the afternoon.</summary>
    public static float MorningShare(double time)
    {
        // The sun's orbit angle is 0 at sunrise (DayCycle.SunDirection's Y crosses up through 0)
        var fromPeak = DayCycle.OrbitAngle(time) - WeatherConfig.MistPeakAfterSunrise * MathF.Tau;
        return MathUtils.Lerp(WeatherConfig.MistAfternoonShare, 1f, 0.5f + 0.5f * MathF.Cos(fromPeak));
    }

    /// <summary>The mist weather (0..1) at <paramref name="time"/> under <paramref name="seed"/>: the spell's strength,
    /// blended from the previous spell's with a smoothstep over the transition, times the hour's
    /// <see cref="MorningShare"/>.</summary>
    public static float At(int seed, double time)
    {
        if (!double.IsFinite(time)) return 0f;
        var spell = SpellAt(time);
        var target = Spell(seed, spell);
        var into = (time - spell * WeatherConfig.MistSpellSeconds) / WeatherConfig.MistTransitionSeconds;
        var drift = into >= 1.0
            ? target
            : MathUtils.Lerp(Spell(seed, spell - 1), target, MathUtils.SmoothStep(MathUtils.Clamp01((float)into)));
        return MathUtils.Clamp01(drift * MorningShare(time));
    }
}
