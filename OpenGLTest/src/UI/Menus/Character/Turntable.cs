using System;
using System.Numerics;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>
/// How the character page's preview is turned and zoomed, GL-free. It turns by itself until it is touched; a drag turns
/// it about its feet and tips it a little, the wheel zooms, easing toward the part being edited the closer it gets. It
/// keeps its own clock (the render time handed to <see cref="Step"/>).
/// </summary>
public sealed class Turntable
{
    /// <summary>The closest zoom; 1 shows the whole character.</summary>
    public const float MaxZoom = 3f;

    private const float RestYaw = -28f;
    private const float RestPitch = 8f;
    private const float MinPitch = -20f;
    private const float MaxPitch = 50f;
    private const float SpinDegreesPerSecond = 22f;
    private const float DegreesPerUnit = 0.45f;
    private const float ZoomPerNotch = 1.18f;
    private const float EaseRate = 12f;

    private float _lastTime = float.NaN;
    private float _zoomTarget = 1f;

    /// <summary>Degrees the character is turned from facing the viewer, positive toward the screen's right.</summary>
    public float Yaw { get; private set; } = RestYaw;

    /// <summary>Degrees the character is seen from above.</summary>
    public float Pitch { get; private set; } = RestPitch;

    public float Zoom { get; private set; } = 1f;

    /// <summary>The height, in blocks above the feet, in the middle of the view when it is zoomed all the way in.</summary>
    public float Focus { get; private set; }

    /// <summary>Whether the player has turned or zoomed it.</summary>
    public bool Touched { get; private set; }

    /// <summary>Puts it back as the page opens, looking at <paramref name="focus"/>.</summary>
    public void Rest(float focus)
    {
        (Yaw, Pitch, Zoom, _zoomTarget, Focus, Touched) = (RestYaw, RestPitch, 1f, 1f, focus, false);
    }

    /// <summary>Holds it at <paramref name="yaw"/> degrees and <paramref name="zoom"/> at once.</summary>
    public void Hold(float yaw, float zoom)
    {
        Touched = true;
        Yaw = yaw;
        Zoom = _zoomTarget = Math.Clamp(zoom, 1f, MaxZoom);
    }

    /// <summary>Turns and tips it by a drag of <paramref name="travel"/> canvas units.</summary>
    public void Turn(Vector2 travel)
    {
        Touched = true;
        Yaw = MathF.IEEERemainder(Yaw + travel.X * DegreesPerUnit, 360f);
        Pitch = Math.Clamp(Pitch + travel.Y * DegreesPerUnit, MinPitch, MaxPitch);
    }

    /// <summary>Zooms by <paramref name="notches"/> of the wheel, in when positive.</summary>
    public void ZoomBy(float notches)
    {
        Touched = true;
        _zoomTarget = Math.Clamp(_zoomTarget * MathF.Pow(ZoomPerNotch, notches), 1f, MaxZoom);
    }

    /// <summary>One frame at <paramref name="timeSeconds"/>: the spin, and the zoom and the focus easing to where they are
    /// headed. The first call moves nothing.</summary>
    public void Step(float timeSeconds, float focus)
    {
        var dt = float.IsNaN(_lastTime) ? 0f : Math.Clamp(timeSeconds - _lastTime, 0f, 0.1f);
        _lastTime = timeSeconds;
        if (!Touched) Yaw = MathF.IEEERemainder(Yaw + SpinDegreesPerSecond * dt, 360f);
        Zoom = MathUtils.Damp(Zoom, _zoomTarget, EaseRate, dt);
        Focus = MathUtils.Damp(Focus, focus, EaseRate, dt);
    }
}
