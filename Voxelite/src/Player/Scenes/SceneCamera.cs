using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Player.Scenes;

/// <summary>
/// A temporary camera over the player's own: it cuts through black to a row of shots (<see cref="SceneShot"/>), one
/// straight after the other, and cuts back. While it holds the view (<see cref="IsViewing"/>) the <see cref="Camera"/> answers with its eye, look
/// and field of view, and nothing of the player's (bob, roll, shake) moves it; the body stays where it is and is drawn
/// whole. It runs on its own clock, so it always ends, whatever happens to who started it. It only shows: what spares the
/// player meanwhile is <see cref="Entities.IMobTarget.InScene"/>. GL-free; main thread only.
/// </summary>
public sealed class SceneCamera
{
    private const float CutSeconds = SceneConfig.CutSeconds;

    private IReadOnlyList<SceneShot> _shots = [];
    private SceneShot _shot;
    private float _shotStart;
    private int _next;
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

    // How far through its move the shot is, eased at both ends; the first one's starts as it comes into view
    private float Along
    {
        get
        {
            var hidden = _next <= 1 ? CutSeconds : 0f;
            return MathUtils.SmoothStep(MathUtils.Clamp01((_time - _shotStart - hidden) / MathF.Max(0.01f, _shot.Seconds - hidden)));
        }
    }

    public Vector3 Eye => Vector3.Lerp(_shot.From, _shot.To, Along);

    public Vector3 Direction => (Vector3.Lerp(_shot.LookAt, _shot.LookTo ?? _shot.LookAt, Along) - Eye).NormalizeSafeOr(-Vector3.UnitZ, 1e-8f);

    public float Fov => _shot.Fov;

    /// <summary>Plays <paramref name="shots"/>, or cuts back from the scene when there are none: what the player is told
    /// (<see cref="Simulation.Scenes.SceneStage.Watching"/>).</summary>
    public void Show(IReadOnlyList<SceneShot> shots)
    {
        if (shots.Count == 0) Stop();
        else Play(shots);
    }

    /// <summary>Starts <paramref name="shots"/>: the cut back begins once their <see cref="SceneShot.Seconds"/> are over.</summary>
    private void Play(IReadOnlyList<SceneShot> shots)
    {
        _shots = shots;
        _next = 0;
        var seconds = 0f;
        foreach (var shot in shots) seconds += shot.Seconds;
        _time = 0f;
        _end = MathF.Max(seconds, 2f * CutSeconds);
        IsActive = true;
        NextShot(0f);
    }

    private void NextShot(float start)
    {
        _shot = _shots[_next++];
        _shotStart = start;
    }

    /// <summary>Cuts back now, or as soon as the way in is done; nothing without a scene or on its way back.</summary>
    public void Stop() => _end = MathF.Min(_end, MathF.Max(_time, 2f * CutSeconds));

    public void Update(float deltaTime)
    {
        if (!IsActive) return;
        _time += deltaTime;
        while (_next < _shots.Count && _time >= _shotStart + _shot.Seconds) NextShot(_shotStart + _shot.Seconds);
        if (_time >= _end + 2f * CutSeconds) IsActive = false;
    }
}
