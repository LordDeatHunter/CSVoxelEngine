using System;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// The blade's two-phase slice combo, GL-free so the punch loop and the tests share it. A press
/// starts a right-to-left swing at once; a click let go while one is playing (<see cref="HeavyCharge"/>) buffers the
/// opposite return swing, which starts (at half power) when the current one finishes, and one let go within
/// <see cref="SwordCombo.ChainWindowSeconds"/> of its end still adds it. Holding the button adds nothing. The animation itself lives in
/// <see cref="PlayerModel"/>; this only decides which swing is active and the power it carries.
/// </summary>
public sealed class SliceCombo
{
    private bool _queued;
    private float _window;
    private bool _nextReturns;

    /// <summary>Whether a swing is currently playing.</summary>
    public bool Active { get; private set; }

    /// <summary>Whether the active swing is the combo's return (left-to-right, half power).</summary>
    public bool ReturnSwing { get; private set; }

    /// <summary>+1 for a right-to-left swing, -1 for the left-to-right return; 0 while idle.</summary>
    public int Direction { get; private set; }

    /// <summary>The button going down: starts a fresh right-to-left swing and returns true, or returns false while a
    /// swing is playing, when the release decides (<see cref="Click"/>).</summary>
    public bool Press()
    {
        if (Active) return false;
        Begin(returnSwing: false);
        return true;
    }

    /// <summary>
    /// A click that began while a swing was playing was let go. While one still plays it buffers the opposite swing and
    /// returns false; otherwise it starts a swing and returns true: the opposite one while the window after the last is
    /// open, else a fresh one.
    /// </summary>
    public bool Click()
    {
        if (Active)
        {
            _queued = true;
            return false;
        }

        Begin(_window > 0f && _nextReturns);
        return true;
    }

    /// <summary>Ages the window after a swing while idle; call once a frame.</summary>
    public void Update(float deltaTime)
    {
        if (!Active) _window = MathF.Max(0f, _window - MathF.Max(0f, deltaTime));
    }

    /// <summary>
    /// Ends the finished swing and starts the buffered opposite swing if one was queued (so the
    /// directions alternate). Returns true when a new swing started, false when the combo went
    /// idle.
    /// </summary>
    public bool Advance()
    {
        if (!Active) return false;

        if (_queued)
        {
            _queued = false;
            Begin(returnSwing: !ReturnSwing);
            return true;
        }

        Active = false;
        _window = SwordCombo.ChainWindowSeconds;
        _nextReturns = !ReturnSwing;
        ReturnSwing = false;
        Direction = 0;
        return false;
    }

    /// <summary>Drops any in-flight swing and buffered input (the item was switched away).</summary>
    public void Reset()
    {
        _queued = false;
        _window = 0f;
        Active = false;
        ReturnSwing = false;
        Direction = 0;
    }

    private void Begin(bool returnSwing)
    {
        Active = true;
        _window = 0f;
        ReturnSwing = returnSwing;
        Direction = returnSwing ? -1 : 1;
    }
}
