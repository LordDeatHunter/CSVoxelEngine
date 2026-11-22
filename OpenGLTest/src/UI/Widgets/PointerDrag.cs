using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// One press-drag-release of the pointer carrying a payload, GL-free: a press picks the payload up, a move of
/// more than <see cref="LiftDistance"/> canvas units lifts it (it then rides the pointer), and the release hands
/// it back with whether it was lifted, so a release in place is a click and a release elsewhere is a drop.
/// The codex and the spell workbench share it.
/// </summary>
public sealed class PointerDrag<T>
{
    /// <summary>How far, in canvas units, the pointer must leave the press before the payload is lifted.</summary>
    public const float LiftDistance = 6f;

    private Vector2 _pressedAt;
    private T _payload = default!;

    /// <summary>Whether a payload is held (pressed and not yet released).</summary>
    public bool IsDown { get; private set; }

    /// <summary>Whether the held payload has left its press point and rides the pointer.</summary>
    public bool IsLifted { get; private set; }

    /// <summary>Picks <paramref name="payload"/> up at <paramref name="at"/>.</summary>
    public void Press(T payload, Vector2 at)
    {
        _payload = payload;
        _pressedAt = at;
        IsDown = true;
        IsLifted = false;
    }

    /// <summary>The pointer is now at <paramref name="at"/>: lifts a held payload once it has moved far enough.</summary>
    public void Move(Vector2 at)
    {
        if (IsDown && !IsLifted && Vector2.Distance(at, _pressedAt) > LiftDistance) IsLifted = true;
    }

    /// <summary>The lifted payload, the one drawn at the pointer; false when nothing is lifted.</summary>
    public bool TryGetLifted(out T payload)
    {
        payload = _payload;
        return IsDown && IsLifted;
    }

    /// <summary>
    /// Lets go. False when nothing was held; otherwise the payload and whether it had been lifted (a drop)
    /// or not (a click).
    /// </summary>
    public bool Release(out T payload, out bool lifted)
    {
        payload = _payload;
        lifted = IsLifted;
        var held = IsDown;
        Cancel();
        return held;
    }

    /// <summary>Drops whatever is held without handing it to anyone.</summary>
    public void Cancel()
    {
        _payload = default!;
        IsDown = false;
        IsLifted = false;
    }
}
