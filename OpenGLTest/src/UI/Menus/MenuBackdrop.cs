using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// Where the main menu's backdrop sits at a moment, GL-free: a snapshot is scaled to cover the screen with a little to
/// spare and drifts slowly within that spare, never showing an edge; without one the drawn dusk sky has blocky clouds
/// sliding across and two ridges of stepped hills. Pure functions of the screen and the window clock.
/// </summary>
public static class MenuBackdrop
{
    /// <summary>How much larger than the screen a snapshot is drawn, so it has room to drift.</summary>
    public const float Overscan = 1.1f;

    /// <summary>How long a snapshot's drift takes to come back to where it started.</summary>
    public const float DriftPeriodSeconds = 60f;

    /// <summary>How many clouds cross the sky.</summary>
    public const int CloudCount = 7;

    /// <summary>A hill column's width, in canvas units.</summary>
    public const float HillStep = 24f;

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

    /// <summary>Cloud <paramref name="index"/>'s top-left at <paramref name="time"/>: in the sky's upper half, sliding right
    /// at its own pace and wrapping round once its <paramref name="width"/> has left the screen.</summary>
    public static Vector2 Cloud(int index, Vector2 screen, float width, float time)
    {
        var speed = 6f + 5f * Hash(index * 3 + 1);
        var span = screen.X + width;
        var x = (Hash(index * 3) * span + time * speed) % span - width;
        var y = screen.Y * (0.06f + 0.34f * Hash(index * 3 + 2));
        return new Vector2(x, y);
    }

    /// <summary>A cloud's size: wider than tall, each its own.</summary>
    public static Vector2 CloudSize(int index) => new(140f + 160f * Hash(index * 7 + 5), 28f + 20f * Hash(index * 7 + 6));

    /// <summary>The height of a ridge's column <paramref name="column"/> above the screen's bottom: a sum of slow waves
    /// rounded to whole steps, so the hills read as blocks. <paramref name="ridge"/> 0 is the far, taller one.</summary>
    public static float HillHeight(int ridge, int column, Vector2 screen)
    {
        var x = column * 0.21f + ridge * 13f;
        var wave = 0.55f + 0.25f * MathF.Sin(x * 0.37f) + 0.15f * MathF.Sin(x * 1.13f + 2f) + 0.05f * MathF.Sin(x * 2.9f);
        var top = screen.Y * (ridge == 0 ? 0.36f : 0.24f) * wave;
        return MathF.Round(top / HillStep * 2f) * HillStep * 0.5f;
    }

    // A fixed fraction in [0, 1) for an integer: spreads the clouds without a random source
    private static float Hash(int n)
    {
        var h = (uint)n * 2654435761u;
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }
}
