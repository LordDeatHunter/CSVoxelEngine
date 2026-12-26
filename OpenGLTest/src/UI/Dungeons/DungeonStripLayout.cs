using System;
using System.Numerics;
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Dungeons;

/// <summary>
/// Lays out the dungeon strip in canvas units: a panel in the top-left corner under the FPS line, the emblem in a well on
/// its left, the dungeon's name and under it one line with the place, the pieces, the keys, the lock and the boss. It is
/// as wide as what is on it and never reaches the boss bar in the middle of the screen: rows that would not fit are
/// counted instead of drawn piece by piece. GL-free.
/// </summary>
public static class DungeonStripLayout
{
    public const float Left = 10f;
    public const float Top = 36f;
    public const float Height = 60f;

    /// <summary>The panel's accent bar, along its left edge.</summary>
    public const float BarWidth = 4f;

    // Every icon at its own texels: a 32-pixel emblem in its well, 16-pixel pieces and lock, a 24-pixel face, the
    // 32-pixel key
    public const float EmblemSize = 32f;
    public const float PieceSize = 16f;
    public const float PieceStride = 19f;
    public const float DoorSize = 16f;
    public const float BossSize = 24f;
    public const float KeySize = 32f;

    /// <summary>The most pieces drawn one by one.</summary>
    public const int MaxIcons = 12;

    private const float WellSize = 40f;
    private const float LineOffset = 13f;

    /// <summary>The widest the strip may be on a canvas: clear of the boss bar centered on it.</summary>
    public static float MaxWidth(Vector2 canvas) =>
        (canvas.X - HudConfig.BossBarWidth) * 0.5f - UiTheme.Space.Lg - Left;

    /// <summary>The plan of <paramref name="readout"/> under the name <paramref name="title"/>;
    /// <paramref name="titleWidth"/> and <paramref name="lineWidth"/> measure a text of the first and of the second
    /// line.</summary>
    public static DungeonStripPlan Plan(in DungeonReadout readout, string title, Vector2 canvas,
        Func<string, float> titleWidth, Func<string, float> lineWidth)
    {
        var maxWidth = MaxWidth(canvas);
        var mainCounted = readout.Main.Total > MaxIcons;
        var extraCounted = readout.Extra.Total > MaxIcons;
        var plan = Place(readout, title, mainCounted, extraCounted, titleWidth, lineWidth, maxWidth);
        // The longer row gives way first
        while (plan.Right > Left + maxWidth && !(mainCounted && extraCounted))
        {
            if (!mainCounted && (extraCounted || readout.Main.Total >= readout.Extra.Total)) mainCounted = true;
            else extraCounted = true;
            plan = Place(readout, title, mainCounted, extraCounted, titleWidth, lineWidth, maxWidth);
        }
        return plan.Plan;
    }

    // The strip with its rows drawn or counted, and how far right what is on its line reaches with the padding
    private static (DungeonStripPlan Plan, float Right) Place(in DungeonReadout readout, string title, bool mainCounted,
        bool extraCounted, Func<string, float> titleWidth, Func<string, float> lineWidth, float maxWidth)
    {
        const float centerY = Top + Height * 0.5f;
        const float titleY = centerY - LineOffset;
        const float lineY = centerY + LineOffset;
        var well = new UiRect(new Vector2(Left + BarWidth + UiTheme.Space.Sm + UiTheme.Space.Xs + WellSize * 0.5f, centerY),
            new Vector2(WellSize));
        var textLeft = well.Right + UiTheme.Space.Md;

        // x is where the next thing on the line starts
        var x = textLeft;
        if (readout.Place.Length > 0) x += lineWidth(readout.Place) + UiTheme.Space.Md;
        var main = RowAt(readout.Main, mainCounted, lineY, lineWidth, ref x);
        var extra = RowAt(readout.Extra, extraCounted, lineY, lineWidth, ref x);
        UiRect? key = null;
        if (readout.Keys is { } keys)
        {
            key = SquareAt(KeySize, lineY, UiTheme.Space.Xs, ref x);
            x += lineWidth(keys.ToString()) + UiTheme.Space.Md;
        }
        UiRect? door = readout.Door == DungeonDoor.None ? null : SquareAt(DoorSize, lineY, UiTheme.Space.Md, ref x);
        UiRect? boss = readout.Boss == DungeonBoss.None ? null : SquareAt(BossSize, lineY, UiTheme.Space.Md, ref x);

        // Each thing left its gap behind it, which is the padding of the last
        var right = MathF.Max(x, textLeft);
        var width = MathF.Min(MathF.Max(right, textLeft + titleWidth(title) + UiTheme.Space.Md) - Left, maxWidth);
        var panel = UiRect.FromTopLeft(new Vector2(Left, Top), new Vector2(width, Height));
        return (new DungeonStripPlan(panel, well, textLeft, titleY, lineY, main, extra, key, door, boss), right);
    }

    private static DungeonRowPlan RowAt(DungeonRow row, bool counted, float centerY, Func<string, float> lineWidth, ref float x)
    {
        if (!row.IsShown) return default;
        var plan = new DungeonRowPlan(x, centerY, counted ? 1 : row.Total, counted);
        x = (counted ? plan.CountLeft + lineWidth(CountText(row.Total, row.Total)) : plan.IconAt(row.Total - 1).Right)
            + UiTheme.Space.Md;
        return plan;
    }

    private static UiRect SquareAt(float size, float centerY, float gap, ref float x)
    {
        var rect = new UiRect(new Vector2(x + size * 0.5f, centerY), new Vector2(size));
        x += size + gap;
        return rect;
    }

    /// <summary>What a counted row says: how many of all are done with.</summary>
    public static string CountText(int done, int total) => $"{done}/{total}";
}
