using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Codex;

/// <summary>
/// GL-free geometry of the codex screen in canvas units (see <see cref="UiCanvas"/>): an open book centered on
/// the canvas. The left page lists the aspects; the right page shows the chosen one (its name and line, its
/// stage track and the items it has been taught by); under both runs the study strip, the held items that can
/// be studied. Every method takes the canvas size, so the draw and the pointer handling read one definition.
/// </summary>
public static class CodexLayout
{
    public const float PanelWidth = 1040f;
    public const float PanelHeight = 620f;
    public const float Pad = 22f;
    public const float TitleHeight = 46f;
    public const float LeftPageWidth = 300f;
    public const float PageGap = 28f;
    public const float AspectRowHeight = 44f;
    public const float AspectRowGap = 4f;
    public const float StageHeight = 58f;
    public const float StageGap = 8f;
    public const float ItemTile = 52f;
    public const float ItemGap = 8f;
    public const float StudyTile = 60f;
    public const float StudyGap = 10f;
    public const float StudyLabelHeight = 26f;

    /// <summary>The most held items the study strip shows.</summary>
    public const int MaxStudyTiles = 13;

    /// <summary>The most aspects the left page lists.</summary>
    public const int MaxAspectRows = 9;

    /// <summary>How many of an aspect's items one row of the right page shows.</summary>
    public const int ItemsPerRow = 8;

    private static float Left(Vector2 canvas) => canvas.X * 0.5f - PanelWidth * 0.5f;
    private static float Top(Vector2 canvas) => canvas.Y * 0.5f - PanelHeight * 0.5f;
    private static float Bottom(Vector2 canvas) => Top(canvas) + PanelHeight;

    /// <summary>The whole book.</summary>
    public static UiRect PanelRect(Vector2 canvas) => new(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight));

    /// <summary>Top-left corner of the title text.</summary>
    public static Vector2 TitleOrigin(Vector2 canvas) => new(Left(canvas) + Pad, Top(canvas) + Pad);

    private static float PagesTop(Vector2 canvas) => Top(canvas) + Pad + TitleHeight;

    /// <summary>Row <paramref name="index"/> of the aspect list on the left page.</summary>
    public static UiRect AspectRect(int index, Vector2 canvas) => UiRect.FromTopLeft(
        new Vector2(Left(canvas) + Pad, PagesTop(canvas) + index * AspectRowHeight),
        new Vector2(LeftPageWidth, AspectRowHeight - AspectRowGap));

    /// <summary>The x where the right page starts.</summary>
    public static float PageLeft(Vector2 canvas) => Left(canvas) + Pad + LeftPageWidth + PageGap;

    /// <summary>How wide the right page is.</summary>
    public const float PageWidth = PanelWidth - Pad * 2f - LeftPageWidth - PageGap;

    /// <summary>Top-left corner of the right page (the chosen aspect's name).</summary>
    public static Vector2 PageOrigin(Vector2 canvas) => new(PageLeft(canvas), PagesTop(canvas));

    /// <summary>The spine between the two pages: a thin vertical rule.</summary>
    public static UiRect SpineRect(Vector2 canvas)
    {
        var top = PagesTop(canvas);
        var bottom = StripTop(canvas) - Pad * 0.5f;
        return new UiRect(new Vector2(PageLeft(canvas) - PageGap * 0.5f, (top + bottom) * 0.5f), new Vector2(2f, bottom - top));
    }

    private const float HeaderHeight = 104f;

    /// <summary>How many stages one row of the stage track holds.</summary>
    public const int StagesPerRow = 2;

    /// <summary>Top-left corner of line <paramref name="line"/> of the chosen aspect's description, under its name.</summary>
    public static Vector2 DescriptionOrigin(int line, Vector2 canvas) =>
        new(PageLeft(canvas), PagesTop(canvas) + 44f + line * 26f);

    private static int StageRows(int count) => (Math.Max(1, count) + StagesPerRow - 1) / StagesPerRow;

    /// <summary>
    /// Stage <paramref name="index"/> of <paramref name="count"/> on the right page's stage track,
    /// <see cref="StagesPerRow"/> a row (a lone stage takes the whole width).
    /// </summary>
    public static UiRect StageRect(int index, int count, Vector2 canvas)
    {
        var columns = Math.Min(Math.Max(1, count), StagesPerRow);
        var width = (PageWidth - StageGap * (columns - 1)) / columns;
        return UiRect.FromTopLeft(
            new Vector2(PageLeft(canvas) + index % columns * (width + StageGap),
                PagesTop(canvas) + HeaderHeight + index / columns * (StageHeight + StageGap)),
            new Vector2(width, StageHeight));
    }

    private static float ItemsTop(Vector2 canvas, int stages) =>
        PagesTop(canvas) + HeaderHeight + StageRows(stages) * (StageHeight + StageGap) + 40f;

    /// <summary>Top-left corner of the "studied" caption over the item tiles of an aspect with <paramref name="stages"/> stages.</summary>
    public static Vector2 ItemsLabelOrigin(Vector2 canvas, int stages) =>
        new(PageLeft(canvas), ItemsTop(canvas, stages) - 30f);

    /// <summary>
    /// Tile <paramref name="index"/> of the items of the chosen aspect (which has <paramref name="stages"/>
    /// stages above them), wrapped <see cref="ItemsPerRow"/> a row.
    /// </summary>
    public static UiRect AspectItemRect(int index, Vector2 canvas, int stages) => UiRect.FromTopLeft(
        new Vector2(PageLeft(canvas) + index % ItemsPerRow * (ItemTile + ItemGap),
            ItemsTop(canvas, stages) + index / ItemsPerRow * (ItemTile + ItemGap)),
        new Vector2(ItemTile));

    private static float StripTop(Vector2 canvas) => Bottom(canvas) - Pad - StudyTile - StudyLabelHeight;

    /// <summary>Top-left corner of the study strip's caption.</summary>
    public static Vector2 StudyLabelOrigin(Vector2 canvas) => new(Left(canvas) + Pad, StripTop(canvas));

    /// <summary>Tile <paramref name="index"/> of the study strip, left to right along the bottom.</summary>
    public static UiRect StudyTileRect(int index, Vector2 canvas) => UiRect.FromTopLeft(
        new Vector2(Left(canvas) + Pad + index * (StudyTile + StudyGap), StripTop(canvas) + StudyLabelHeight),
        new Vector2(StudyTile));

    /// <summary>
    /// What <paramref name="point"/> lands on, with <paramref name="aspects"/> aspects listed and
    /// <paramref name="rows"/> items in the study strip (each capped by what the screen shows). Anything on
    /// the book that is not an aspect row or a study tile is <see cref="CodexHitKind.Book"/>.
    /// </summary>
    public static CodexHit HitAt(Vector2 point, Vector2 canvas, int aspects, int rows)
    {
        if (!PanelRect(canvas).Contains(point)) return new CodexHit(CodexHitKind.None);

        for (var i = 0; i < Math.Min(aspects, MaxAspectRows); i++)
            if (AspectRect(i, canvas).Contains(point)) return new CodexHit(CodexHitKind.Aspect, i);
        for (var i = 0; i < Math.Min(rows, MaxStudyTiles); i++)
            if (StudyTileRect(i, canvas).Contains(point)) return new CodexHit(CodexHitKind.Item, i);
        return new CodexHit(CodexHitKind.Book);
    }
}
