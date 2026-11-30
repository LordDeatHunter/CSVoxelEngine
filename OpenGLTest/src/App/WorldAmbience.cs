using System;
using VoxelEngine.Audio;
using VoxelEngine.Rendering;

namespace VoxelEngine.App;

/// <summary>
/// The surface ambience and the rain bed, driven once a frame: from the frame's lighting while a world plays, silenced
/// on the menu, loading and saving screens. Owned by Program; main thread only.
/// </summary>
internal sealed class WorldAmbience : IDisposable
{
    private readonly AmbienceManager _ambience = new();
    private readonly RainAmbience _rain = new();

    /// <summary>Both beds read from this frame's <paramref name="lighting"/> at an eye at <paramref name="eyeY"/>.</summary>
    internal void Update(FrameLighting lighting, double deltaTime, float eyeY)
    {
        var dt = Step(deltaTime);
        _ambience.Update(lighting.Dayness, lighting.Air.Outdoor, lighting.UnderwaterT, dt);
        _rain.Update(lighting.Air.Weather.Rain, lighting.EyeSkyLight, lighting.UnderwaterT, lighting.EyeDepthBelowGround,
            eyeY, dt);
    }

    /// <summary>
    /// The menu, loading and saving screens have no world to hear: the lighting there is a default (night, open
    /// sky) or the last world's, so the eye is reported indoors with no rain, which mutes a clip still playing,
    /// starts no new one and eases the rain loop out.
    /// </summary>
    internal void Silence(double deltaTime)
    {
        var dt = Step(deltaTime);
        _ambience.Update(dayness: 0f, outdoor: 0f, underwater: 0f, dt);
        _rain.Update(rain: 0f, skyLight: 0f, underwater: 0f, depthBelowGround: 0f, eyeY: 0f, dt);
    }

    private static float Step(double deltaTime) => (float)MathUtils.Clamp(deltaTime, 0.0, 0.25);

    public void Dispose()
    {
        _ambience.Dispose();
        _rain.Dispose();
    }
}
