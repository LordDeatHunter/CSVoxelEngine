using System;

namespace VoxelEngine.Weather;

/// <summary>
/// One world's weather: on an authoritative world (singleplayer, the server) the seeded <see cref="WeatherCycle"/>,
/// unless a <c>/weather</c> command holds a kind for a while (<see cref="Force"/>), blended in and back out to the
/// cycle; on a client the state its server last sent (<see cref="Mirror"/>). Main thread only.
/// </summary>
public sealed class WeatherClock(int seed)
{
    private WeatherKind _forcedKind;
    private float _forcedStrength;
    private double _forcedFrom = double.NegativeInfinity;
    private double _forcedUntil = double.NegativeInfinity;
    private WeatherState? _mirrored;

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

    /// <summary>A client takes the weather its server reports.</summary>
    public void Mirror(in WeatherState state) => _mirrored = state.Sanitized();

    /// <summary>The weather at the lighting clock <paramref name="time"/>.</summary>
    public WeatherState At(double time)
    {
        if (_mirrored is { } mirrored) return mirrored;
        var cycle = WeatherCycle.At(seed, time);
        if (time < _forcedFrom || time > _forcedUntil + WeatherConfig.TransitionSeconds) return cycle;

        // A quick fade in from what it replaced, and the cycle's own transition back out once it ends
        var fadeIn = MathUtils.Clamp01((float)((time - _forcedFrom) / (WeatherConfig.TransitionSeconds * 0.1)));
        var fadeOut = MathUtils.Clamp01((float)((time - _forcedUntil) / WeatherConfig.TransitionSeconds));
        return WeatherState.Lerp(cycle, WeatherState.Of(_forcedKind, _forcedStrength),
            MathUtils.SmoothStep(fadeIn) * (1f - MathUtils.SmoothStep(fadeOut)));
    }
}
