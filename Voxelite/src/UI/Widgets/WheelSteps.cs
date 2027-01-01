using System;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// Turns wheel deltas into whole steps, for what moves one item per notch (the hotbar, a staff's spell slot, the
/// Codex Arcana's lists). A mouse notch is a delta of 1, but a touchpad, a high-resolution wheel or a smooth-scrolling
/// driver sends one movement as many small fractions: they add up here until they make a notch. One delta is never more
/// than one step, because some Linux compositors report a plain mouse notch as 1.5.
/// </summary>
public sealed class WheelSteps
{
    // Fractions such as ten times 0.1 may sum to just under a whole notch
    private const float RoundingSlack = 1e-3f;

    private float _pending;

    /// <summary>Adds a wheel delta and returns the step it completes: 1 for wheel up, -1 for wheel down, 0 for none yet.
    /// The fraction left over waits for the next delta, unless that one turns the other way.</summary>
    public int Add(float delta)
    {
        if (delta * _pending < 0f) _pending = 0f;
        _pending += Math.Clamp(delta, -1f, 1f);
        var steps = (int)(_pending + MathF.CopySign(RoundingSlack, _pending));
        _pending -= steps;
        return steps;
    }
}
