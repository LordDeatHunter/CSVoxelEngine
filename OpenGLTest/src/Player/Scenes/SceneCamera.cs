using System;
using System.Numerics;

namespace VoxelEngine.Player.Scenes;

/// <summary>
/// A temporary camera over the player's own: it cuts through black to a fixed shot (<see cref="SceneShot"/>), pushes slowly
/// in, and cuts back. While it holds the view (<see cref="IsViewing"/>) the <see cref="Camera"/> answers with its eye, look
/// and field of view, and nothing of the player's (bob, roll, shake) moves it; the body stays where it is and is drawn
/// whole. It runs on its own clock, so it always ends, whatever happens to who started it. It only shows: what spares the
/// player meanwhile is <see cref="Entities.IMobTarget.InScene"/>. GL-free; main thread only.
/// </summary>
public sealed class SceneCamera
{
    private const float CutSeconds = SceneConfig.CutSeconds;

    private SceneShot _shot;
    private float _time;
    // When the cut back begins
    private float _end;

    /// <summary>Whether a scene is on, its cuts included.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Whether the screen shows the scene's own view.</summary>
    public bool IsViewing => IsActive && _time >= CutSeconds && _time < _end + CutSeconds;

    /// <summary>Whether the player has no hand in the game: from the first moment until the view is back on them.</summary>
    public bool HoldsPlayer => IsActive && _time < _end + CutSeconds;

    /// <summary>How black the screen is, 0 to 1: full at the moment the view changes, either way.</summary>
    public float Black
    {
        get
        {
            if (!IsActive) return 0f;
            var toScene = 1f - MathF.Abs(_time - CutSeconds) / CutSeconds;
            var back = 1f - MathF.Abs(_time - _end - CutSeconds) / CutSeconds;
            return MathUtils.SmoothStep(MathUtils.Clamp01(MathF.Max(toScene, back)));
        }
    }

    public Vector3 Eye => Vector3.Lerp(_shot.From, _shot.To,
        MathUtils.SmoothStep(MathUtils.Clamp01((_time - CutSeconds) / MathF.Max(0.01f, _shot.Seconds - CutSeconds))));

    public Vector3 Direction => (_shot.LookAt - Eye).NormalizeSafeOr(-Vector3.UnitZ, 1e-8f);

    public float Fov => _shot.Fov;

    /// <summary>Starts <paramref name="shot"/>: the cut back begins <see cref="SceneShot.Seconds"/> from now.</summary>
    public void Play(in SceneShot shot)
    {
        _shot = shot;
        _time = 0f;
        _end = MathF.Max(shot.Seconds, 2f * CutSeconds);
        IsActive = true;
    }

    /// <summary>Cuts back now, or as soon as the way in is done; nothing without a scene or on its way back.</summary>
    public void Stop() => _end = MathF.Min(_end, MathF.Max(_time, 2f * CutSeconds));

    public void Update(float deltaTime)
    {
        if (!IsActive) return;
        _time += deltaTime;
        if (_time >= _end + 2f * CutSeconds) IsActive = false;
    }
}
