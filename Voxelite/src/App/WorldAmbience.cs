using System;
using VoxelEngine.Audio;
using VoxelEngine.Audio.Ambient;
using VoxelEngine.Entities;
using VoxelEngine.Rendering;

namespace VoxelEngine.App;

/// <summary>
/// The surface ambience, the rain bed, the wind over open country, the thunder, the caves' own sounds, the wind past the player's glider and the bosses' music, driven once a frame: from the
/// frame's lighting and the world's bosses while a world plays, silenced
/// on the menu, loading and saving screens. While music plays the ambience, the rain and the winds give way to it
/// (<see cref="MusicDuck"/>); the glider's wind is the player's own movement and stays. The ambience clips are decoded
/// once, after the first world shown has its near chunks meshed (the <see cref="WorldLoadGate"/> rule),
/// so the decode stays off the mesh pool's busiest seconds. Owned by Program; main thread only.
/// </summary>
internal sealed class WorldAmbience : IDisposable
{
    private readonly AmbienceManager _ambience = new();
    private readonly RainAmbience _rain = new();
    private readonly GlideWind _wind = new();
    private readonly OpenWind _openWind = new();
    private readonly CaveAmbience _cave = new(Random.Shared);
    private readonly Thunder _thunder = new();
    private readonly BossMusic _music = new();
    private readonly MusicDuck _duck = new();
    private WorldLoadGate? _clipGate =
        new(StreamingConfig.LoadReadyRadiusChunks, StreamingConfig.LoadTimeoutSeconds);

    /// <summary>The beds read from this frame's <paramref name="lighting"/> at <paramref name="world"/>'s eye, the wind
    /// from its glide, the music from the boss nearest it.</summary>
    internal void Update(FrameLighting lighting, double deltaTime, World world)
    {
        var dt = Step(deltaTime);
        var eyeY = world.Camera.Position.Y;
        LoadClipsOnceMeshed(world, deltaTime);
        UpdateMusic(BossSelection.MusicNear(world.Mobs, world.Camera.Position), dt);
        _ambience.Update(lighting.Dayness, lighting.Air.Outdoor, lighting.UnderwaterT, _duck, dt);
        _rain.Update(lighting.Air.Weather.Rain, lighting.EyeSkyLight, lighting.UnderwaterT, lighting.EyeDepthBelowGround,
            eyeY, _duck.Level, dt);
        _openWind.Update(lighting.Air.Weather, lighting.Air.Outdoor, lighting.UnderwaterT, eyeY, _duck.Level, dt);
        _cave.Update(world, CaveAmbience.Share(lighting.EyeDepthBelowGround, lighting.EyeSkyLight, eyeY), lighting.UnderwaterT,
            _duck.Level, dt);
        _thunder.Update(world.Clock.LightingTime, lighting.Air.Weather.Storm, RainAmbience.DepthFade(lighting.EyeDepthBelowGround),
            world.Sounds);
        var glide = world.Camera.Glide;
        _wind.Update(glide.IsOpen ? glide.SpeedShare : null, dt);
    }

    /// <summary>
    /// The menu, loading and saving screens have no world to hear: the lighting there is a default (night, open
    /// sky) or the last world's, so the eye is reported indoors with no rain, which mutes a clip still playing,
    /// starts no new one and eases the rain loop and the music out.
    /// </summary>
    internal void Silence(double deltaTime)
    {
        var dt = Step(deltaTime);
        UpdateMusic(null, dt);
        _ambience.Update(dayness: 0f, outdoor: 0f, underwater: 0f, _duck, dt);
        _rain.Update(rain: 0f, skyLight: 0f, underwater: 0f, depthBelowGround: 0f, eyeY: 0f, _duck.Level, dt);
        _openWind.Silence(dt);
        _cave.Silence(dt);
        _wind.Update(speedShare: null, dt);
    }

    // The music first, so the ambience gives way in the very frame a track starts. Another source of music joins the
    // duck's signal here
    private void UpdateMusic((string Track, bool Fighting)? boss, float deltaTime)
    {
        _music.Update(boss);
        _duck.Update(_music.IsPlaying, deltaTime);
    }

    // Walks the ready sphere each frame only until it is meshed (or the gate's timeout passes), once per process.
    private void LoadClipsOnceMeshed(World world, double deltaTime)
    {
        if (_clipGate == null || !_clipGate.Update(world.GetChunkManager(), world.Camera.Position, deltaTime))
            return;
        _clipGate = null;
        _ambience.LoadClips();
    }

    private static float Step(double deltaTime) => (float)MathUtils.Clamp(deltaTime, 0.0, 0.25);

    public void Dispose()
    {
        _ambience.Dispose();
        _rain.Dispose();
        _openWind.Dispose();
        _cave.Dispose();
        _wind.Dispose();
        _music.Dispose();
    }
}
