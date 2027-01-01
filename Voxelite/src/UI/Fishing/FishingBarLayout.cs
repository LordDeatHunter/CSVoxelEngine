using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Fishing;

/// <summary>
/// GL-free geometry of the reel minigame's HUD bar in canvas units (see <see cref="UiCanvas"/>), centered across the
/// canvas below its middle: a label row naming what to do (or how it ended), the catch's progress strip, the bar with its
/// highlighted zone and marker, and the outside timer under it. <see cref="MarkerX"/> and <see cref="Zone"/> map the
/// minigame's -1..1 bar onto it, so the draw shows exactly the rules' numbers.
/// </summary>
public static class FishingBarLayout
{
    public const float BarWidth = 440f;
    public const float BarHeight = 22f;
    public const float MarkerWidth = 8f;
    public const float StripHeight = 6f;
    public const float Gap = 6f;
    public const float LabelHeight = 24f;
    public const float FramePadding = 12f;

    // The bar's middle, as a share of the canvas height: under the crosshair, clear of the hotbar and the vitals
    private const float CenterShare = 0.66f;

    /// <summary>The bar itself.</summary>
    public static UiRect Bar(Vector2 canvas) =>
        new(new Vector2(canvas.X * 0.5f, canvas.Y * CenterShare), new Vector2(BarWidth, BarHeight));

    /// <summary>The highlighted zone on the bar, ±<paramref name="zoneHalfWidth"/> of the -1..1 bar around its middle.</summary>
    public static UiRect Zone(Vector2 canvas, float zoneHalfWidth)
    {
        var bar = Bar(canvas);
        return new UiRect(bar.Center, new Vector2(BarWidth * zoneHalfWidth, BarHeight));
    }

    /// <summary>Where the marker at <paramref name="marker"/> (-1..1, clamped to the bar's ends) sits across the canvas.</summary>
    public static float MarkerX(Vector2 canvas, float marker) =>
        Bar(canvas).Center.X + MathUtils.Clamp(marker, -1f, 1f) * BarWidth * 0.5f;

    /// <summary>The catch's progress strip, above the bar.</summary>
    public static UiRect ProgressStrip(Vector2 canvas)
    {
        var bar = Bar(canvas);
        return UiRect.FromTopLeft(new Vector2(bar.Left, bar.Top - Gap - StripHeight), new Vector2(BarWidth, StripHeight));
    }

    /// <summary>The outside timer strip, under the bar.</summary>
    public static UiRect OutsideStrip(Vector2 canvas)
    {
        var bar = Bar(canvas);
        return UiRect.FromTopLeft(new Vector2(bar.Left, bar.Bottom + Gap), new Vector2(BarWidth, StripHeight));
    }

    /// <summary>The label row, above the progress strip.</summary>
    public static UiRect Label(Vector2 canvas)
    {
        var strip = ProgressStrip(canvas);
        return UiRect.FromTopLeft(new Vector2(strip.Left, strip.Top - Gap - LabelHeight), new Vector2(BarWidth, LabelHeight));
    }

    /// <summary>The frame behind the whole group.</summary>
    public static UiRect Frame(Vector2 canvas)
    {
        var label = Label(canvas);
        var outside = OutsideStrip(canvas);
        var top = label.Top - FramePadding * 0.5f;
        var bottom = outside.Bottom + FramePadding;
        return UiRect.FromTopLeft(new Vector2(label.Left - FramePadding, top),
            new Vector2(BarWidth + FramePadding * 2f, bottom - top));
    }
}
