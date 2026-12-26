using System;
using System.Numerics;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// The guide pages' geometry in the open book's texels (<see cref="BookMenuLayout.Texels"/>), GL-free and shared by their
/// renderer and their hit test: the section tabs down the book's left edge, the search field and the list on the left page
/// (a grid of pictures, structures as rows), and on the right page a structure's plan with its slider and buttons.
/// </summary>
internal static class GuideLayout
{
    public const int Columns = 5;
    public const int Rows = 6;
    public const int StructureRows = 5;

    private const float Left = BookMenuLayout.LeftPageX;
    private const float Right = BookMenuLayout.RightPageX;
    private const float PageWidth = BookMenuLayout.PageWidth;
    private const float ListTop = 40f;
    private const float CellHeight = 16f;
    private const float RowHeight = 19f;
    private const float PlanTop = 62f;
    private const float PlanSide = 40f;
    private const float SliderY = 112f;
    private const float SliderX = Right + 16f;
    private const float SliderWidth = 60f;
    private const float ButtonY = 129f;

    public static UiRect SectionTab(Vector2 canvas, int section) =>
        BookMenuLayout.Texels(canvas, 3f - BookMenuLayout.SideTabWidth, 16f + section * 23f, BookMenuLayout.SideTabWidth, 20f);

    public static UiRect Search(Vector2 canvas) => BookMenuLayout.Texels(canvas, Left, 27f, PageWidth, 11f);

    /// <summary>How many things of a section are shown at once.</summary>
    public static int SlotsOf(GuideSection section) => section == GuideSection.Multiblocks ? StructureRows : Columns * Rows;

    private static int ColumnsOf(GuideSection section) => section == GuideSection.Multiblocks ? 1 : Columns;

    /// <summary>The place of the shown thing at <paramref name="slot"/>, row by row.</summary>
    public static UiRect Slot(Vector2 canvas, GuideSection section, int slot)
    {
        if (section == GuideSection.Multiblocks)
            return BookMenuLayout.Texels(canvas, Left, ListTop + slot * RowHeight, PageWidth, RowHeight - 1f);
        const float cell = PageWidth / Columns;
        return BookMenuLayout.Texels(canvas, Left + slot % Columns * cell, ListTop + slot / Columns * CellHeight, cell, CellHeight);
    }

    /// <summary>The index in the list of the first thing shown when the list starts at <paramref name="row"/>.</summary>
    public static int FirstShown(GuideSection section, int row) => row * ColumnsOf(section);

    /// <summary>The first row a list of <paramref name="count"/> things may start at, clamped.</summary>
    public static int ClampRow(GuideSection section, int row, int count)
    {
        var columns = ColumnsOf(section);
        return Math.Clamp(row, 0, Math.Max(0, (count + columns - 1) / columns - SlotsOf(section) / columns));
    }

    /// <summary>One cell of the plan of a <paramref name="size"/>-block structure, seen from above with its front at the
    /// foot of the page.</summary>
    public static UiRect PlanCell(Vector2 canvas, int right, int back, int size)
    {
        var side = MathF.Floor(MathF.Min(13f, PlanSide / size));
        var left = Right + (PageWidth - side * size) * 0.5f;
        var top = PlanTop + (PlanSide - side * size) * 0.5f;
        return BookMenuLayout.Texels(canvas, left + right * side, top + (size - 1 - back) * side, side, side);
    }

    /// <summary>The foot of the plan, under its front row.</summary>
    public static Vector2 PlanFoot(Vector2 canvas) => BookMenuLayout.Point(canvas, Right + PageWidth * 0.5f, PlanTop + PlanSide + 1f);

    public static UiRect Slider(Vector2 canvas) => BookMenuLayout.Texels(canvas, SliderX, SliderY, SliderWidth, 4f);

    /// <summary>The slider's knob on <paramref name="layer"/> of <paramref name="size"/>.</summary>
    public static UiRect Knob(Vector2 canvas, int layer, int size) =>
        BookMenuLayout.Texels(canvas, SliderX - 3f + SliderWidth * layer / Math.Max(1, size - 1), SliderY - 3f, 6f, 10f);

    /// <summary>The layer the slider means with the pointer at <paramref name="x"/>, however far past its ends.</summary>
    public static int LayerAt(Vector2 canvas, float x, int size)
    {
        var track = Slider(canvas);
        return Math.Clamp((int)MathF.Round((x - track.Left) / track.Size.X * (size - 1)), 0, size - 1);
    }

    public static UiRect ShowButton(Vector2 canvas) => BookMenuLayout.Texels(canvas, Right, ButtonY, 62f, 13f);

    public static UiRect NotesButton(Vector2 canvas) => BookMenuLayout.Texels(canvas, Right + 64f, ButtonY, 28f, 13f);

    /// <summary>What <paramref name="point"/> lands on; the plan's controls only answer while <paramref name="planOpen"/>,
    /// the slider also only while the plan itself is shown.</summary>
    public static GuideHit HitAt(Vector2 point, Vector2 canvas, GuideView view, bool planOpen)
    {
        for (var i = 0; i < GuideCatalog.Sections.Count; i++)
            if (SectionTab(canvas, i).Contains(point)) return new GuideHit(GuideHitKind.Section, i);
        if (Search(canvas).Contains(point)) return new GuideHit(GuideHitKind.Search);
        var first = FirstShown(view.Section, view.Row);
        for (var slot = 0; slot < SlotsOf(view.Section) && first + slot < view.Listed.Count; slot++)
            if (Slot(canvas, view.Section, slot).Contains(point)) return new GuideHit(GuideHitKind.Entry, first + slot);
        if (!planOpen || view.Chosen?.Pattern is not { } pattern) return default;
        if (ShowButton(canvas).Contains(point)) return new GuideHit(GuideHitKind.ShowInWorld);
        if (NotesButton(canvas).Contains(point)) return new GuideHit(GuideHitKind.Notes);
        if (view.ShowsNotes) return default;
        var track = Slider(canvas);
        var reach = new UiRect(track.Center, track.Size + new Vector2(8f, 9f) * BookMenuLayout.Scale(canvas));
        return reach.Contains(point) ? new GuideHit(GuideHitKind.Slider, LayerAt(canvas, point.X, pattern.Size)) : default;
    }
}
