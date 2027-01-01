using System;
using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// GL-free geometry of a panel holding a searched list, in canvas units: a title row, the search field under it, the
/// scrolled rows and a footer line. The waystone screen's teleport list and the map's waypoint list are both this one;
/// the draw is <c>SearchListRenderer</c>, the typed query and the scroll <see cref="SearchListState"/>.
/// </summary>
public readonly record struct SearchListLayout(UiRect Panel)
{
    public const float TitleHeight = 40f;
    public const float SearchHeight = 40f;
    public const float FooterHeight = 36f;
    public const float Gap = 10f;

    /// <summary>From one row's top to the next one's.</summary>
    public const float RowHeight = 44f;

    // What a row leaves free under it
    private const float RowGap = 4f;

    /// <summary>The wheel scrolls this many rows a notch.</summary>
    public const int WheelStepRows = 3;

    private UiRect Content => PanelFrameLayout.Standard(Panel).Content;

    /// <summary>The title row.</summary>
    public UiRect TitleRow
    {
        get
        {
            var content = Content;
            return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, TitleHeight));
        }
    }

    /// <summary>The search field, under the title.</summary>
    public UiRect SearchBox
    {
        get
        {
            var content = Content;
            return UiRect.FromTopLeft(new Vector2(content.Left, content.Top + TitleHeight + Gap),
                new Vector2(content.Size.X, SearchHeight));
        }
    }

    /// <summary>The footer line.</summary>
    public UiRect Footer
    {
        get
        {
            var content = Content;
            return UiRect.FromTopLeft(new Vector2(content.Left, content.Bottom - FooterHeight),
                new Vector2(content.Size.X, FooterHeight));
        }
    }

    /// <summary>The list viewport, between the search field and the footer.</summary>
    public UiRect List
    {
        get
        {
            var top = SearchBox.Bottom + Gap;
            var footer = Footer;
            return UiRect.FromTopLeft(new Vector2(footer.Left, top),
                new Vector2(footer.Size.X, MathF.Max(0f, footer.Top - Gap - top)));
        }
    }

    /// <summary>The scroll offset clamped for this many rows.</summary>
    public float ClampedOffset(float offset, int rowCount) =>
        ScrollList.Clamp(offset, rowCount * RowHeight, List.Size.Y);

    /// <summary>Row <paramref name="row"/> of the list scrolled by <paramref name="offset"/>.</summary>
    public UiRect RowRect(int row, float offset)
    {
        var list = List;
        return UiRect.FromTopLeft(new Vector2(list.Left, list.Top + ScrollList.RowTop(row, offset, RowHeight)),
            new Vector2(list.Size.X, RowHeight - RowGap));
    }

    /// <summary>The row of <paramref name="rowCount"/> under <paramref name="point"/> with the list scrolled by
    /// <paramref name="offset"/> (clamped here), or null outside the list and past the last row.</summary>
    public int? RowAt(Vector2 point, int rowCount, float offset)
    {
        var list = List;
        if (point.X < list.Left || point.X >= list.Right) return null;
        return ScrollList.RowAt(point.Y - list.Top, ClampedOffset(offset, rowCount), RowHeight, rowCount, list.Size.Y);
    }
}
