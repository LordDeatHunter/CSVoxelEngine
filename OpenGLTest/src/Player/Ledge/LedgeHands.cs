namespace VoxelEngine.Player.Ledge;

/// <summary>
/// Whether a mouse button may act while the hands are on a ledge (or an open glider, which takes them alike,
/// <see cref="Camera.HandsTaken"/>), or have just been (GL-free; <c>GameplayInput</c> owns one). Nothing acts while the body holds a ledge, whatever the button did before; a button down while the hands were on
/// the ledge, or on the frame they let go of it, stays spent until it is let go, so it never fires by itself when the
/// body drops or stands up on top, and a click is never sent before the server has heard the hold end.
/// </summary>
public sealed class LedgeHands
{
    private bool _wasOnLedge;

    /// <summary>Whether the left button is spent: down since the hands were on a ledge.</summary>
    public bool LeftSpent { get; private set; }

    /// <summary>Whether the right button is spent: down since the hands were on a ledge.</summary>
    public bool RightSpent { get; private set; }

    /// <summary>Whether the left button may act now, with the body on a ledge or not.</summary>
    public bool MayLeftAct(bool onLedge) => !onLedge && !LeftSpent;

    /// <summary>Whether the right button may act now, with the body on a ledge or not.</summary>
    public bool MayRightAct(bool onLedge) => !onLedge && !RightSpent;

    /// <summary>Notes the frame's hold (after the physics ran) and the buttons as they are.</summary>
    public void Update(bool onLedge, bool leftDown, bool rightDown)
    {
        var spending = onLedge || _wasOnLedge;
        LeftSpent = leftDown && (LeftSpent || spending);
        RightSpent = rightDown && (RightSpent || spending);
        _wasOnLedge = onLedge;
    }

    /// <summary>Forgets everything (a world switch).</summary>
    public void Reset()
    {
        _wasOnLedge = LeftSpent = RightSpent = false;
    }
}
