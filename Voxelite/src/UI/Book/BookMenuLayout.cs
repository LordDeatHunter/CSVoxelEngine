using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Book;

/// <summary>
/// The Codex Arcana menu's geometry, GL-free and shared by its renderer and its hit test. The open book is its
/// background art (<see cref="ArtWidth"/> by <see cref="ArtHeight"/> texels) drawn at a whole number of canvas units
/// per texel (<see cref="Scale"/>), and everything on it is placed in those texels: the two pages, the tabs standing
/// over its top edge, the aspect grid, the study page's search field, grid and plate, the spell rows, the circle and the rename
/// button.
/// </summary>
internal static class BookMenuLayout
{
    public const int ArtWidth = 240;
    public const int ArtHeight = 156;

    /// <summary>The Codex Arcana's page tabs, one for each <see cref="BookMenuTab"/>.</summary>
    public const int TabCount = 4;

    public const int AspectColumns = 5;
    public const int ItemColumns = 5;
    public const int ItemRows = 6;
    public const int SpellRows = 8;

    /// <summary>How far the guide's section tabs stand out over the book's left edge, in texels.</summary>
    public const float SideTabWidth = 19f;

    internal const float PageWidth = 92f;
    internal const float LeftPageX = 17f;
    internal const float RightPageX = 131f;
    private const float PageTop = 13f;
    private const float PageHeight = 130f;
    private const float TabWidth = 40f;
    private const float TabHeight = 13f;
    private const float Cell = 18f;
    private const float GridTop = 27f;
    private const float FusedGap = 10f;
    private const float ItemGridTop = 40f;
    private const float SpellTop = 27f;
    private const float SpellRowHeight = 14f;

    /// <summary>Canvas units per texel of the book: the largest whole number that fits the book and its tabs.</summary>
    public static float Scale(Vector2 canvas) =>
        Math.Clamp(MathF.Floor(MathF.Min(canvas.X / (ArtWidth + 2f * SideTabWidth), canvas.Y / (ArtHeight + 2f * TabHeight + 10f))), 2f, 8f);

    /// <summary>The whole book.</summary>
    public static UiRect Book(Vector2 canvas)
    {
        var scale = Scale(canvas);
        return new UiRect(canvas * 0.5f + new Vector2(0f, TabHeight * 0.5f * scale), new Vector2(ArtWidth, ArtHeight) * scale);
    }

    /// <summary>A rectangle given in the book's texels.</summary>
    public static UiRect Texels(Vector2 canvas, float x, float y, float width, float height)
    {
        var book = Book(canvas);
        var scale = Scale(canvas);
        return UiRect.FromTopLeft(new Vector2(book.Left + x * scale, book.Top + y * scale), new Vector2(width, height) * scale);
    }

    /// <summary>A point given in the book's texels.</summary>
    public static Vector2 Point(Vector2 canvas, float x, float y)
    {
        var book = Book(canvas);
        return new Vector2(book.Left, book.Top) + new Vector2(x, y) * Scale(canvas);
    }

    public static UiRect LeftPage(Vector2 canvas) => Texels(canvas, LeftPageX, PageTop, PageWidth, PageHeight);

    public static UiRect RightPage(Vector2 canvas) => Texels(canvas, RightPageX, PageTop, PageWidth, PageHeight);

    /// <summary>The tab of page <paramref name="tab"/>, standing over the book's top edge.</summary>
    public static UiRect Tab(Vector2 canvas, int tab) =>
        Texels(canvas, LeftPageX + 2f + tab * (TabWidth + 2f), -TabHeight + 3f, TabWidth, TabHeight);

    public static UiRect Close(Vector2 canvas) => Texels(canvas, ArtWidth - 17f - 34f, -TabHeight + 3f, 34f, TabHeight);

    /// <summary>The cell of the aspect at <paramref name="index"/> of the page's order, <paramref name="baseCount"/>
    /// base aspects first and the fused ones under their own heading.</summary>
    public static UiRect AspectCell(Vector2 canvas, int index, int baseCount)
    {
        var fused = index >= baseCount;
        var local = fused ? index - baseCount : index;
        var top = fused ? FusedTop(baseCount) + FusedGap : GridTop;
        return Texels(canvas, LeftPageX + 1f + local % AspectColumns * Cell, top + local / AspectColumns * (Cell - 1f), Cell, Cell - 1f);
    }

    /// <summary>The y (texels) of the fused aspects' heading.</summary>
    public static float FusedTop(int baseCount) => GridTop + (baseCount + AspectColumns - 1) / AspectColumns * (Cell - 1f) + 1f;

    /// <summary>The search field over the study grid, and in the same place over the guide's lists.</summary>
    public static UiRect Search(Vector2 canvas) => Texels(canvas, LeftPageX, 27f, PageWidth, 11f);

    /// <summary>The cell of the shown item at <paramref name="slot"/> (row by row).</summary>
    public static UiRect ItemCell(Vector2 canvas, int slot) =>
        Texels(canvas, LeftPageX + 1f + slot % ItemColumns * Cell, ItemGridTop + slot / ItemColumns * (Cell - 2f), Cell, Cell - 2f);

    /// <summary>The first row the study grid may start at for <paramref name="count"/> items, clamped.</summary>
    public static int ClampItemRow(int row, int count) =>
        Math.Clamp(row, 0, Math.Max(0, (count + ItemColumns - 1) / ItemColumns - ItemRows));

    public static UiRect SpellRow(Vector2 canvas, int row) =>
        Texels(canvas, LeftPageX, SpellTop + row * SpellRowHeight, PageWidth, SpellRowHeight - 1f);

    public static int ClampSpellRow(int row, int count) => Math.Clamp(row, 0, Math.Max(0, count - SpellRows));

    /// <summary>The middle of the drawn spell circle and its ring's radius, in canvas units.</summary>
    public static (Vector2 Center, float Radius) Circle(Vector2 canvas) =>
        (Point(canvas, RightPageX + PageWidth * 0.5f, 52f), 25f * Scale(canvas));

    public static UiRect RenameButton(Vector2 canvas) => Texels(canvas, RightPageX + 24f, 128f, 44f, 12f);

    public static UiRect RenameField(Vector2 canvas) => Texels(canvas, RightPageX + 2f, 112f, PageWidth - 4f, 13f);

    /// <summary>What <paramref name="point"/> lands on, for a view on <paramref name="tab"/> listing
    /// <paramref name="aspects"/> aspects (<paramref name="baseCount"/> of them base), <paramref name="items"/> items
    /// from <paramref name="itemRow"/> and <paramref name="spells"/> spells from <paramref name="spellRow"/>.</summary>
    public static BookMenuHit HitAt(Vector2 point, Vector2 canvas, BookMenuTab tab, int aspects, int baseCount, int items,
        int itemRow, int spells, int spellRow, bool spellChosen)
    {
        for (var i = 0; i < TabCount; i++)
            if (Tab(canvas, i).Contains(point)) return new BookMenuHit(BookMenuHitKind.Tab, i);
        if (Close(canvas).Contains(point)) return new BookMenuHit(BookMenuHitKind.Close);
        if (!Book(canvas).Contains(point)) return default;
        switch (tab)
        {
            case BookMenuTab.Aspects:
                for (var i = 0; i < aspects; i++)
                    if (AspectCell(canvas, i, baseCount).Contains(point)) return new BookMenuHit(BookMenuHitKind.Aspect, i);
                break;
            case BookMenuTab.Study:
                if (Search(canvas).Contains(point)) return new BookMenuHit(BookMenuHitKind.Search);
                for (var slot = 0; slot < ItemColumns * ItemRows; slot++)
                {
                    var index = itemRow * ItemColumns + slot;
                    if (index >= items) break;
                    if (ItemCell(canvas, slot).Contains(point)) return new BookMenuHit(BookMenuHitKind.Item, index);
                }
                if (RightPage(canvas).Contains(point)) return new BookMenuHit(BookMenuHitKind.StudyPlate);
                break;
            case BookMenuTab.Spells:
                for (var row = 0; row < SpellRows && spellRow + row < spells; row++)
                    if (SpellRow(canvas, row).Contains(point)) return new BookMenuHit(BookMenuHitKind.Spell, spellRow + row);
                if (spellChosen && RenameButton(canvas).Contains(point)) return new BookMenuHit(BookMenuHitKind.Rename);
                if (spellChosen && RenameField(canvas).Contains(point)) return new BookMenuHit(BookMenuHitKind.RenameField);
                break;
        }
        return new BookMenuHit(BookMenuHitKind.Book);
    }
}
