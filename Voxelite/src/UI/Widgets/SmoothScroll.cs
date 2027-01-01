using System;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// A list's scroll offset that eases toward where the wheel, a track click or a reveal sent it, GL-free. The
/// draw and the hit-test both read <see cref="Shown"/>, so a click lands on the row drawn under it mid-glide; a
/// wheel notch adds to <see cref="Target"/>, so quick notches add up instead of being lost to the glide. A thumb drag
/// or a reset jumps. It keeps its own clock (the render time handed to <see cref="Step"/>), like the panel's
/// transition. Offsets are canvas units; callers clamp on write and read as before.
/// </summary>
public sealed class SmoothScroll
{
    // Within this many canvas units the glide snaps onto its target
    private const float SnapDistance = 0.5f;

    private float _lastTime = float.NaN;

    /// <summary>Where the list is heading.</summary>
    public float Target { get; private set; }

    /// <summary>Where the list is drawn and hit-tested this frame.</summary>
    public float Shown { get; private set; }

    /// <summary>Glides toward <paramref name="offset"/>.</summary>
    public void EaseTo(float offset) => Target = offset;

    /// <summary>Puts the list at <paramref name="offset"/> at once (a thumb drag, a reset).</summary>
    public void JumpTo(float offset)
    {
        Target = offset;
        Shown = offset;
    }

    /// <summary>Moves the list and where it is heading by <paramref name="delta"/>, for content that moved under it.</summary>
    public void Shift(float delta)
    {
        Target += delta;
        Shown += delta;
    }

    /// <summary>Moves <see cref="Shown"/> toward <see cref="Target"/> by the time since the last call: an exponential
    /// approach that covers most of the way in <see cref="UiConfig.ScrollEaseSeconds"/> (the first call moves
    /// nothing).</summary>
    public void Step(float timeSeconds)
    {
        var dt = float.IsNaN(_lastTime) ? 0f : Math.Clamp(timeSeconds - _lastTime, 0f, 0.1f);
        _lastTime = timeSeconds;
        var gap = Target - Shown;
        Shown = MathF.Abs(gap) <= SnapDistance
            ? Target
            : Shown + gap * (1f - MathF.Exp(-dt * 3f / UiConfig.ScrollEaseSeconds));
    }
}
