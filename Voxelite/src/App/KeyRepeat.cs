using System;
using Silk.NET.Input;

namespace VoxelEngine.App;

/// <summary>
/// Repeats a held editing key the way the system repeats a held letter: once after
/// <see cref="UiConfig.KeyRepeatDelaySeconds"/>, then every <see cref="UiConfig.KeyRepeatIntervalSeconds"/>. The window
/// reports a held letter again and again but any other key (a paste, Backspace, an arrow) only once, so
/// <see cref="InputEvents"/> asks here each frame. A new press takes over from the key before it.
/// </summary>
internal sealed class KeyRepeat
{
    private Key? _key;
    private double _wait;

    /// <summary>A key went down: it starts repeating after the delay, or null when the pressed key is not one that does.</summary>
    internal void Press(Key? key)
    {
        _key = key;
        _wait = UiConfig.KeyRepeatDelaySeconds;
    }

    /// <summary>Once a frame: the key to press again now, or null. One <paramref name="held"/> no longer calls held stops
    /// repeating until its next press.</summary>
    internal Key? Step(double deltaTime, Func<Key, bool> held)
    {
        if (_key is not { } key) return null;
        if (!held(key))
        {
            _key = null;
            return null;
        }
        _wait -= deltaTime;
        if (_wait > 0) return null;
        // A long frame repeats once, not once for every interval it lasted
        _wait = Math.Max(0, _wait + UiConfig.KeyRepeatIntervalSeconds);
        return key;
    }
}
