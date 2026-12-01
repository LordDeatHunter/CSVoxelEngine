using System;
using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// A row of equal-width tabs with a gap between them, GL-free (the [E] panel's filter chips and its side panel's page
/// buttons). The hit-test uses the very rectangles the draw does, so a point in a gap belongs to no tab.
/// </summary>
public readonly record struct TabStripLayout(UiRect Strip, int Count, float Gap)
{
    public float TabWidth => Count <= 0 ? 0f : MathF.Max(0f, (Strip.Size.X - Gap * (Count - 1)) / Count);

    /// <summary>The rectangle of tab <paramref name="index"/>.</summary>
    public UiRect Tab(int index) =>
        UiRect.FromTopLeft(new Vector2(Strip.Left + index * (TabWidth + Gap), Strip.Top),
            new Vector2(TabWidth, Strip.Size.Y));

    /// <summary>The tab under <paramref name="point"/>, or -1.</summary>
    public int TabAt(Vector2 point)
    {
        for (var i = 0; i < Count; i++)
            if (Tab(i).Contains(point)) return i;
        return -1;
    }
}
