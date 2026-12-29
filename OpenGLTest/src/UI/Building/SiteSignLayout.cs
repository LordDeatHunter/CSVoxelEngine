using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Building;

/// <summary>
/// GL-free geometry of a building site's sign (<c>SiteSignRenderer</c>), in canvas units: a framed card to the right of the
/// crosshair, so the site itself stays in view, with a plate under it saying what a right-click does.
/// </summary>
public static class SiteSignLayout
{
    private const float Width = 560f;
    private const float RowHeight = 74f;
    private const float RowGap = 6f;
    private const float Padding = 20f;
    private const float HeaderHeight = 82f;
    private const float FromCrosshair = 170f;
    private const float HintGap = 18f;
    // Lifts it all off the pickup notes over the hotbar, for the longest sign
    private const float Lift = 36f;

    /// <summary>The hint plate's height.</summary>
    public const float HintHeight = 52f;

    /// <summary>The space the hint's text keeps from its plate's ends.</summary>
    public const float HintPadding = 24f;

    /// <summary>The widest a hint's text may run.</summary>
    public static float HintMaxWidth(Vector2 canvas) => canvas.X * 0.6f;

    public static UiRect Panel(int rows, Vector2 canvas)
    {
        var height = HeaderHeight + rows * (RowHeight + RowGap) + Padding;
        return UiRect.FromTopLeft(new Vector2(canvas.X * 0.5f + FromCrosshair, (canvas.Y - height - HintGap - HintHeight) * 0.5f - Lift),
            new Vector2(Width, height));
    }

    /// <summary>The heading's and the subtitle's middles, from the panel's left padding.</summary>
    public static (Vector2 Title, Vector2 Subtitle) Heading(in UiRect panel) =>
        (new Vector2(panel.Left + Padding, panel.Top + 30f), new Vector2(panel.Left + Padding, panel.Top + 60f));

    /// <summary>The width a line inside the panel has.</summary>
    public const float LineWidth = Width - 2f * Padding;

    public static UiRect Row(in UiRect panel, int index) => UiRect.FromTopLeft(
        new Vector2(panel.Left + Padding, panel.Top + HeaderHeight + index * (RowHeight + RowGap)), new Vector2(LineWidth, RowHeight));

    /// <summary>The icon's box at the row's left.</summary>
    public static UiRect Icon(in UiRect row) => new(new Vector2(row.Left + RowHeight * 0.5f, row.Center.Y), new Vector2(RowHeight - 16f));

    /// <summary>The name's left middle, over the count and the bar.</summary>
    public static Vector2 Name(in UiRect row) => new(row.Left + RowHeight + 6f, row.Top + 22f);

    /// <summary>The count's left middle.</summary>
    public static Vector2 Count(in UiRect row) => new(row.Left + RowHeight + 6f, row.Bottom - 20f);

    /// <summary>The right end of what is said about the player's own stock.</summary>
    public static Vector2 Stock(in UiRect row) => new(row.Right - 14f, row.Top + 22f);

    public static UiRect Bar(in UiRect row)
    {
        var left = row.Left + RowHeight + 116f;
        return UiRect.FromTopLeft(new Vector2(left, row.Bottom - 26f), new Vector2(row.Right - 14f - left, 12f));
    }

    /// <summary>The hint's plate for a text <paramref name="textWidth"/> wide, centered under the crosshair and the sign.</summary>
    public static UiRect Hint(in UiRect panel, float textWidth, Vector2 canvas) =>
        new(new Vector2(canvas.X * 0.5f, panel.Bottom + HintGap + HintHeight * 0.5f), new Vector2(textWidth + 2f * HintPadding, HintHeight));
}
