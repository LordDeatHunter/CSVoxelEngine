using System;
using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// Where a scrolling list's scrollbar thumb sits in its track, GL-free: its length is the visible share of the
/// content (never under <see cref="UiConfig.ScrollThumbMinLength"/>), its travel the scroll's share of the most it can
/// scroll. A list that fits its view has no scrollbar.
/// </summary>
public static class ScrollbarLayout
{
    /// <summary>
    /// The thumb inside <paramref name="track"/> for <paramref name="content"/> canvas units of content seen through a
    /// <paramref name="view"/> high window scrolled by <paramref name="offset"/> (clamped); null when nothing scrolls.
    /// </summary>
    public static UiRect? Thumb(UiRect track, float content, float view, float offset)
    {
        if (content <= view || view <= 0f || track.Size.Y <= 0f)
            return null;
        var length = MathF.Min(track.Size.Y, MathF.Max(UiConfig.ScrollThumbMinLength, track.Size.Y * view / content));
        var share = Math.Clamp(offset / (content - view), 0f, 1f);
        var top = track.Top + (track.Size.Y - length) * share;
        return UiRect.FromTopLeft(new Vector2(track.Left, top), new Vector2(track.Size.X, length));
    }

    /// <summary>Whether more content lies above (<paramref name="offset"/> past 0) and below the view.</summary>
    public static (bool Above, bool Below) Overflow(float content, float view, float offset) =>
        (offset > 0.5f, offset < content - view - 0.5f);
}
