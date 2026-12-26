using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.CompassPanel;

/// <summary>GL-free geometry of the compass's panel in canvas units, centered on the canvas and as tall as its rows: a title,
/// a row per kind of icon with its switch at the right end, and a hint. The draw (<c>CompassPanelRenderer</c>) and the clicks
/// (<see cref="CompassPanelView.Click"/>) read this one definition.</summary>
public static class CompassPanelLayout
{
    private const float PanelWidth = 560f;
    private const float TitleHeight = 40f;
    private const float RowHeight = 44f;
    private const float RowGap = 4f;
    private const float HintHeight = 52f;
    private const float Gap = 8f;
    private static readonly Vector2 SwitchSize = new(84f, 32f);

    /// <summary>The panel for <paramref name="rows"/> rows.</summary>
    public static UiRect Panel(Vector2 canvas, int rows)
    {
        var frame = PanelFrameLayout.Standard(default);
        var chrome = (frame.BorderWidth + frame.Padding) * 2f + frame.AccentHeight;
        return new UiRect(canvas * 0.5f, new Vector2(PanelWidth, chrome + TitleHeight + Gap + rows * RowHeight + Gap + HintHeight));
    }

    private static UiRect Content(Vector2 canvas, int rows) => PanelFrameLayout.Standard(Panel(canvas, rows)).Content;

    /// <summary>The title row.</summary>
    public static UiRect Title(Vector2 canvas, int rows)
    {
        var content = Content(canvas, rows);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, TitleHeight));
    }

    /// <summary>Row <paramref name="index"/> of <paramref name="rows"/>.</summary>
    public static UiRect Row(Vector2 canvas, int rows, int index)
    {
        var title = Title(canvas, rows);
        return UiRect.FromTopLeft(new Vector2(title.Left, title.Bottom + Gap + index * RowHeight),
            new Vector2(title.Size.X, RowHeight - RowGap));
    }

    /// <summary>The switch at a row's right end; a click anywhere on the row flips it.</summary>
    public static UiRect Switch(UiRect row) =>
        new(new Vector2(row.Right - (row.Size.Y - SwitchSize.Y + SwitchSize.X) * 0.5f, row.Center.Y), SwitchSize);

    /// <summary>The hint under the rows.</summary>
    public static UiRect Hint(Vector2 canvas, int rows)
    {
        var content = Content(canvas, rows);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Bottom - HintHeight), new Vector2(content.Size.X, HintHeight));
    }

    /// <summary>The row under <paramref name="point"/>, or null.</summary>
    public static int? RowAt(Vector2 point, Vector2 canvas, int rows)
    {
        for (var i = 0; i < rows; i++)
            if (Row(canvas, rows, i).Contains(point)) return i;
        return null;
    }
}
