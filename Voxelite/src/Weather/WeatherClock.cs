using System;

namespace VoxelEngine.Weather;

/// <summary>
/// One world's weather: on an authoritative world (singleplayer, the server) the seeded <see cref="WeatherCycle"/>,
/// unless a <c>/weather</c> command holds a kind for a while (<see cref="Force"/>), blended in and back out to the
/// cycle, with the mist's own drift (<see cref="MistCycle"/>) unless a <c>/mist</c> command holds a strength
/// (<see cref="ForceMist"/>); on a client the state its server last sent (<see cref="Mirror"/>). Main thread only.
/// Neither hold is saved: a reloaded world resumes the seeded weather its clock stands in.
/// </summary>
public sealed class WeatherClock(int seed)
{
    private WeatherKind _forcedKind;
    private float _forcedStrength;
    private double _forcedFrom = double.NegativeInfinity;
    private double _forcedUntil = double.NegativeInfinity;
    private WeatherState? _mirrored;
    private float? _forcedMist;

    /// <summary>
    /// Holds <paramref name="kind"/> at <paramref name="strength"/> from <paramref name="now"/> for
    /// <paramref name="seconds"/> (clamped to <see cref="WeatherConfig.MaxForcedSeconds"/>), blending in from the
    /// weather it replaces and back out to the cycle afterwards.
    /// </summary>
    public void Force(WeatherKind kind, float strength, double now, double seconds)
    {
        _forcedKind = kind;
        _forcedStrength = MathUtils.Clamp01(strength);
        _forcedFrom = now;
        _forcedUntil = now + Math.Clamp(seconds, 0.0, WeatherConfig.MaxForcedSeconds);
    }

    /// <summary>Holds the mist at <paramref name="strength"/> (clamped to 0..1) until another call; null returns it to
    /// the seeded drift.</summary>
    public void ForceMist(float? strength) =>
        _forcedMist = strength is { } s && float.IsFinite(s) ? MathUtils.Clamp01(s) : null;

    /// <summary>A client takes the weather its server reports.</summary>
    public void Mirror(in WeatherState state) => _mirrored = state.Sanitized();

    /// <summary>The weather at the lighting clock <paramref name="time"/>.</summary>
    public WeatherState At(double time)
    {
        if (_mirrored is { } mirrored) return mirrored;
        return Sky(time) with { Mist = _forcedMist ?? MistCycle.At(seed, time) };
    }

    // The cloud cover, precipitation and storm at the clock: the cycle, or a held kind blended over it
    private WeatherState Sky(double time)
    {
        var cycle = WeatherCycle.At(seed, time);
        if (time < _forcedFrom || time > _forcedUntil + WeatherConfig.TransitionSeconds) return cycle;

        // A quick fade in from what it replaced, and the cycle's own transition back out once it ends
        var fadeIn = MathUtils.Clamp01((float)((time - _forcedFrom) / (WeatherConfig.TransitionSeconds * 0.1)));
        var fadeOut = MathUtils.Clamp01((float)((time - _forcedUntil) / WeatherConfig.TransitionSeconds));
        return WeatherState.Lerp(cycle, WeatherState.Of(_forcedKind, _forcedStrength),
            MathUtils.SmoothStep(fadeIn) * (1f - MathUtils.SmoothStep(fadeOut)));
    }
}
