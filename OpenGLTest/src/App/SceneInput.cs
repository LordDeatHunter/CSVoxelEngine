using Silk.NET.Input;
using VoxelEngine.Platform;

namespace VoxelEngine.App;

/// <summary>
/// The input of a player whose view a scene has taken (<see cref="Player.Scenes.SceneCamera"/>): nothing reaches the body or
/// the world but the wish to leave, Escape pressed or jump held for a moment, which cuts back at once and tells the
/// authoritative side once the view is back on the player (<see cref="World.SkipScene"/>), so they are spared until then.
/// </summary>
internal sealed class SceneInput(InputManager inputManager)
{
    private bool _wasHeld;
    private bool _skipped;
    private bool _escapeWasPressed;
    private float _jumpHeld;

    /// <summary>What this frame of the scene asks of the caller.</summary>
    internal enum Frame
    {
        /// <summary>No scene holds the player: play on.</summary>
        None,
        /// <summary>One took the player this frame: put every screen away.</summary>
        Began,
        /// <summary>It holds the player.</summary>
        Held,
        /// <summary>It let the player go this frame.</summary>
        Ended,
    }

    internal Frame Update(World w, float deltaTime)
    {
        var scene = w.Camera.Scene;
        if (!scene.HoldsPlayer)
        {
            if (!_wasHeld) return Frame.None;
            _wasHeld = false;
            if (_skipped) w.SkipScene();
            return Frame.Ended;
        }

        var escape = inputManager.Keyboard?.IsKeyPressed(Key.Escape) == true;
        var jump = inputManager.Keyboard?.IsKeyPressed(Key.Space) == true;
        var began = !_wasHeld;
        if (began)
        {
            _wasHeld = true;
            _skipped = false;
            // A key already down as it begins is no wish to leave it
            _escapeWasPressed = true;
            _jumpHeld = jump ? float.NegativeInfinity : 0f;
        }
        _jumpHeld = jump ? _jumpHeld + deltaTime : 0f;
        if (!_skipped && ((escape && !_escapeWasPressed) || _jumpHeld >= SceneConfig.SkipHoldSeconds))
        {
            _skipped = true;
            scene.Stop();
        }
        _escapeWasPressed = escape;
        return began ? Frame.Began : Frame.Held;
    }

    /// <summary>Forgets the scene of a world that closed.</summary>
    internal void Reset() => _wasHeld = _skipped = false;
}
