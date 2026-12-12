using System;

namespace VoxelEngine.Weather;

/// <summary>
/// The world's weather at one moment, each part 0..1: how much of the sky the clouds cover
/// (<see cref="Cloudiness"/>), how hard it comes down (<see cref="Precipitation"/>, rain or snow or blown dust depending
/// on where it falls), how stormy it is (<see cref="Storm"/>: lightning, darker clouds) and how thick the mist lies
/// (<see cref="Mist"/>, its own drift, <see cref="MistCycle"/>). Global: every column shares it, and the server sends
/// it to every client with the day clock.
/// </summary>
public readonly record struct WeatherState(float Cloudiness, float Precipitation, float Storm, float Mist = 0f)
{
    /// <summary>A clear sky.</summary>
    public static readonly WeatherState Clear = new(WeatherConfig.ClearCloudiness, 0f, 0f);

    /// <summary>The weather a spell of <paramref name="kind"/> at <paramref name="strength"/> (0..1) settles at: a
    /// clear or overcast sky has no strength of its own, rain falls at the strength, and a storm adds its lightning on
    /// top of rain at least as hard.</summary>
    public static WeatherState Of(WeatherKind kind, float strength)
    {
        strength = MathUtils.Clamp01(strength);
        return kind switch
        {
            WeatherKind.Overcast => new WeatherState(WeatherConfig.OvercastCloudiness, 0f, 0f),
            WeatherKind.Rain => new WeatherState(MathUtils.Lerp(0.8f, 1f, strength), strength, 0f),
            WeatherKind.Storm => new WeatherState(1f, MathUtils.Lerp(0.7f, 1f, strength), strength),
            _ => Clear,
        };
    }

    /// <summary>Each part moved from <paramref name="a"/> toward <paramref name="b"/> by <paramref name="t"/>.</summary>
    public static WeatherState Lerp(in WeatherState a, in WeatherState b, float t) => new(
        MathUtils.Lerp(a.Cloudiness, b.Cloudiness, t),
        MathUtils.Lerp(a.Precipitation, b.Precipitation, t),
        MathUtils.Lerp(a.Storm, b.Storm, t),
        MathUtils.Lerp(a.Mist, b.Mist, t));

    /// <summary>The state with every part clamped to 0..1 and a non-finite part read as clear's, so a malformed wire
    /// value never reaches the renderer.</summary>
    public WeatherState Sanitized() => new(
        Safe(Cloudiness, WeatherConfig.ClearCloudiness), Safe(Precipitation, 0f), Safe(Storm, 0f), Safe(Mist, 0f));

    private static float Safe(float v, float fallback) => float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : fallback;
}
