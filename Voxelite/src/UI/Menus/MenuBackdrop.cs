using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// Where the main menu's snapshot backdrop sits at a moment, GL-free: scaled to cover the screen with a little to spare,
/// it drifts slowly within that spare, never showing an edge. A pure function of the screen and the window clock.
/// </summary>
public static class MenuBackdrop
{
    /// <summary>How much larger than the screen a snapshot is drawn, so it has room to drift.</summary>
    public const float Overscan = 1.1f;

    /// <summary>How long a snapshot's drift takes to come back to where it started.</summary>
    public const float DriftPeriodSeconds = 60f;

    /// <summary>The snapshot's rectangle at <paramref name="time"/>: an <paramref name="image"/>-shaped box covering
    /// <paramref name="screen"/> scaled by <see cref="Overscan"/>, its center drifting on a slow ellipse.</summary>
    public static UiRect Cover(Vector2 screen, Vector2 image, float time)
    {
        var scale = MathF.Max(screen.X / image.X, screen.Y / image.Y) * Overscan;
        var size = image * scale;
        var spare = (size - screen) * 0.5f;
        var phase = time / DriftPeriodSeconds * MathF.Tau;
        var drift = new Vector2(MathF.Sin(phase) * spare.X, MathF.Sin(phase * 2f + 1f) * spare.Y) * 0.9f;
        return new UiRect(screen * 0.5f + drift, size);
    }
}
