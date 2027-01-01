using System;

namespace VoxelEngine.Audio;

/// <summary>
/// How much of the ambience beds (the day and night clips, the rain) is heard under music: all of it with none, fading
/// evenly to silence over <see cref="AudioConfig.MusicDuckOutSeconds"/> once a track plays and back over
/// <see cref="AudioConfig.MusicDuckInSeconds"/> once it ends or fades out. Only their volume moves: a clip under way runs on
/// unheard and is heard again where it has got to. Free of any audio device, so tests drive it.
/// </summary>
internal sealed class MusicDuck
{
    /// <summary>The share of the ambience heard, 0..1.</summary>
    internal float Level { get; private set; } = 1f;

    /// <summary>Whether music plays this frame; no ambience clip starts while it does.</summary>
    internal bool MusicPlays { get; private set; }

    /// <summary>One frame of <paramref name="deltaTime"/> seconds, with or without music.</summary>
    internal void Update(bool musicPlays, float deltaTime)
    {
        MusicPlays = musicPlays;
        var step = Math.Max(0f, deltaTime);
        Level = MathUtils.Clamp01(musicPlays
            ? Level - step / AudioConfig.MusicDuckOutSeconds
            : Level + step / AudioConfig.MusicDuckInSeconds);
    }
}
