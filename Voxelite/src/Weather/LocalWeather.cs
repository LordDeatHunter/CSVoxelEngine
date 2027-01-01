using System;
using VoxelEngine.Effects.Climate;

namespace VoxelEngine.Weather;

/// <summary>
/// The weather as it shows at the eye, each part 0..1, GL-free: the global <see cref="WeatherState"/> turned into
/// what falls there by the eye's climate (<see cref="Resolve"/>) — snow where it is cold, blown dust over the hot dry
/// lands, rain elsewhere — and faded away above the cloud slab toward the sky islands and below the barrier, where no
/// weather reaches. <see cref="Cloudiness"/>, <see cref="Storm"/> and <see cref="Mist"/> carry the global sky through
/// the same fade.
/// </summary>
public readonly record struct LocalWeather(float Rain, float Snow, float Dust, float Cloudiness, float Storm, float Mist)
{
    /// <summary>No weather at all (hell, the sky islands).</summary>
    public static readonly LocalWeather None = new(0f, 0f, 0f, 0f, 0f, 0f);

    /// <summary>How much falls in all, whatever its form.</summary>
    public float Precipitation => Rain + Snow + Dust;

    /// <summary>
    /// The weather at an eye whose climate is (<paramref name="warmth"/>, <paramref name="wetness"/>) when
    /// <paramref name="climateKnown"/> (an unknown column reads as the temperate band, so rain), under
    /// <paramref name="state"/>, with <paramref name="reach"/> (0..1) of it reaching the eye's height: precipitation
    /// turns to snow over <see cref="WeatherConfig.SnowColdStart"/>..<see cref="WeatherConfig.SnowColdFull"/> of
    /// coldness, and over the hot dry lands (the desert's own weighting, <c>BiomeGrade</c>'s) it falls as nothing
    /// and blows as dust instead, a storm raising it even with little rain in the spell.
    /// </summary>
    public static LocalWeather Resolve(in WeatherState state, bool climateKnown, float warmth, float wetness, float reach)
    {
        reach = MathUtils.Clamp01(reach);
        if (reach <= 0f) return None;
        var cold = climateKnown
            ? MathUtils.SmoothStep(WeatherConfig.SnowColdStart, WeatherConfig.SnowColdFull, EyeClimate.Coldness(warmth))
            : 0f;
        var desert = climateKnown ? MathF.Min(EyeClimate.Warmness(warmth), MathUtils.Clamp01(1f - wetness)) : 0f;
        var p = state.Precipitation * reach;
        var wet = p * (1f - desert);
        return new LocalWeather(
            wet * (1f - cold),
            wet * cold,
            MathF.Max(state.Precipitation, state.Storm) * desert * reach,
            state.Cloudiness * reach,
            state.Storm * reach * (1f - cold),
            state.Mist * reach);
    }

    /// <summary>How much of the weather reaches an eye at <paramref name="altitude"/> (the realm layer's 0..1 shift
    /// above the cloud slab, <c>LayerClimate.AltitudeTarget</c>) and <paramref name="hell"/> (0..1 below the barrier):
    /// all of it on the ground, fading out as the eye climbs through the clouds to the sky islands, none in hell.</summary>
    public static float Reach(float altitude, float hell) =>
        (1f - MathUtils.Clamp01(altitude)) * (1f - MathUtils.Clamp01(hell));

    /// <summary>Each part eased from <paramref name="current"/> toward <paramref name="target"/> over
    /// <paramref name="dt"/> seconds at <see cref="WeatherConfig.LocalEaseRate"/>.</summary>
    public static LocalWeather Ease(in LocalWeather current, in LocalWeather target, float dt)
    {
        var rate = WeatherConfig.LocalEaseRate;
        return new LocalWeather(
            MathUtils.Damp(current.Rain, target.Rain, rate, dt),
            MathUtils.Damp(current.Snow, target.Snow, rate, dt),
            MathUtils.Damp(current.Dust, target.Dust, rate, dt),
            MathUtils.Damp(current.Cloudiness, target.Cloudiness, rate, dt),
            MathUtils.Damp(current.Storm, target.Storm, rate, dt),
            MathUtils.Damp(current.Mist, target.Mist, rate, dt));
    }
}
