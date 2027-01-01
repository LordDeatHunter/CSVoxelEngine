using System;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Weather;

/// <summary>
/// The weather as a pure function of the world seed and the lighting clock, GL-free: time is cut into spells of
/// <see cref="WeatherConfig.SpellSeconds"/>, each drawing its kind and strength from a hash of (seed, spell), and the
/// first <see cref="WeatherConfig.TransitionSeconds"/> of a spell blend from the last one into it. Being a function of
/// the clock, it needs no saving: a reloaded world resumes the weather its saved clock stood in.
/// </summary>
public static class WeatherCycle
{
    // Salts the spell hash away from every worldgen hash of the same seed
    private const int Salt = 0x5EA7;

    /// <summary>The kind and strength (0..1) of spell number <paramref name="spell"/> under <paramref name="seed"/>.</summary>
    public static (WeatherKind Kind, float Strength) Spell(int seed, long spell)
    {
        var h = SplitMix64.Hash((int)spell, (int)(spell >> 32), seed ^ Salt);
        var roll = SplitMix64.Unit(h, 0)
                   * (WeatherConfig.ClearChance + WeatherConfig.OvercastChance + WeatherConfig.RainChance + WeatherConfig.StormChance);
        var strength = MathUtils.Lerp(WeatherConfig.MinSpellStrength, 1f, SplitMix64.Unit(h, 1));
        if ((roll -= WeatherConfig.ClearChance) < 0f) return (WeatherKind.Clear, 0f);
        if ((roll -= WeatherConfig.OvercastChance) < 0f) return (WeatherKind.Overcast, 0f);
        return roll < WeatherConfig.RainChance ? (WeatherKind.Rain, strength) : (WeatherKind.Storm, strength);
    }

    /// <summary>The spell the clock <paramref name="time"/> falls in (negative before the clock's zero).</summary>
    public static long SpellAt(double time) => (long)Math.Floor(time / WeatherConfig.SpellSeconds);

    /// <summary>
    /// The weather at <paramref name="time"/> under <paramref name="seed"/>: the spell's own state once its transition
    /// is over, and a smoothstep blend from the previous spell's into it during the transition, so the weather never
    /// jumps.
    /// </summary>
    public static WeatherState At(int seed, double time)
    {
        if (!double.IsFinite(time)) return WeatherState.Clear;
        var spell = SpellAt(time);
        var (kind, strength) = Spell(seed, spell);
        var target = WeatherState.Of(kind, strength);
        var into = (time - spell * WeatherConfig.SpellSeconds) / WeatherConfig.TransitionSeconds;
        if (into >= 1.0) return target;
        var (lastKind, lastStrength) = Spell(seed, spell - 1);
        return WeatherState.Lerp(WeatherState.Of(lastKind, lastStrength), target,
            MathUtils.SmoothStep(MathUtils.Clamp01((float)into)));
    }
}
