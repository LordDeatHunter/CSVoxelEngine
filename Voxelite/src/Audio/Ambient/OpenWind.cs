using System;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Weather;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// The wind over open country: a quiet bed that grows with the height of the land, the clouds and most of all a storm of
/// rain, snow or dust, and is gone under a roof, in a cave, under water and in hell. Read from the weather and the light at
/// this side's own eye, so nothing of it is sent.
/// </summary>
internal sealed class OpenWind : IDisposable
{
    private readonly AmbientLoop _loop = new(AudioConfig.OpenWindLoopPath, AudioConfig.OpenWindCalmCutoffHz, AudioConfig.OpenWindEaseRate);

    /// <summary>How hard it blows, 0..1, at height <paramref name="eyeY"/> under a sky as cloudy as
    /// <paramref name="clouds"/> with a storm (or snow, or dust) of <paramref name="storm"/>.</summary>
    internal static float Strength(float clouds, float storm, float eyeY)
    {
        var height = MathUtils.SmoothStep(AudioConfig.OpenWindLowY, AudioConfig.OpenWindHighY, eyeY);
        return MathUtils.Clamp01(AudioConfig.OpenWindCalm + AudioConfig.OpenWindHeight * height
            + AudioConfig.OpenWindClouds * MathUtils.Clamp01(clouds) + AudioConfig.OpenWindStorm * MathUtils.Clamp01(storm));
    }

    /// <summary>One frame at the eye: <paramref name="outdoor"/> its share of open sky and <paramref name="underwater"/> how
    /// far it is under water; <paramref name="musicDuck"/> is what music leaves of the ambience.</summary>
    internal void Update(in LocalWeather weather, float outdoor, float underwater, float eyeY, float musicDuck, float deltaTime)
    {
        var strength = Strength(weather.Cloudiness, MathF.Max(weather.Storm, MathF.Max(weather.Snow, weather.Dust)), eyeY);
        var open = outdoor * (1f - MathUtils.Clamp01(underwater)) * (1f - LayerClimate.HellTarget(eyeY));
        _loop.Update(strength * open, MathUtils.Lerp(AudioConfig.OpenWindCalmCutoffHz, AudioConfig.OpenWindStrongCutoffHz, strength),
            AudioConfig.OpenWindVolume * musicDuck, deltaTime);
    }

    /// <summary>Eases it out where there is no world to hear.</summary>
    internal void Silence(float deltaTime) =>
        _loop.Update(0f, AudioConfig.OpenWindCalmCutoffHz, AudioConfig.OpenWindVolume, deltaTime);

    public void Dispose() => _loop.Dispose();
}
