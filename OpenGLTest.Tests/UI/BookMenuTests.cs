using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.Book;
using Xunit;

namespace VoxelEngine.Tests.UI;

/// <summary>
/// The Codex Arcana's menu: every tab, aspect cell, item cell and spell row is hit at its own middle
/// (<see cref="BookMenuLayout"/>), and an aspect's page never tells more than the study has earned
/// (<see cref="BookAspectNotes"/>).
/// </summary>
public sealed class BookMenuTests
{
    public BookMenuTests() => TestContent.EnsureLoaded();

    private static readonly Vector2[] Canvases = [new(1920f, 1080f), new(2560f, 1080f), new(1920f, 1440f)];

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    [Fact]
    public void EveryControlIsHitAtItsOwnMiddleOnEveryCanvas()
    {
        var aspects = BookMenuLists.Aspects(Catalog).Count;
        var baseCount = Catalog.Base.Count;
        const int items = 40;
        const int spells = 12;
        foreach (var canvas in Canvases)
        {
            BookMenuHit Hit(Vector2 point, BookMenuTab tab) =>
                BookMenuLayout.HitAt(point, canvas, tab, aspects, baseCount, items, 0, spells, 0, spellChosen: true);

            for (var tab = 0; tab < BookMenuLayout.TabCount; tab++)
                Assert.Equal(new BookMenuHit(BookMenuHitKind.Tab, tab), Hit(BookMenuLayout.Tab(canvas, tab).Center, BookMenuTab.Aspects));
            Assert.Equal(BookMenuHitKind.Close, Hit(BookMenuLayout.Close(canvas).Center, BookMenuTab.Study).Kind);
            for (var i = 0; i < aspects; i++)
                Assert.Equal(new BookMenuHit(BookMenuHitKind.Aspect, i),
                    Hit(BookMenuLayout.AspectCell(canvas, i, baseCount).Center, BookMenuTab.Aspects));
            for (var slot = 0; slot < BookMenuLayout.ItemColumns * BookMenuLayout.ItemRows; slot++)
                Assert.Equal(new BookMenuHit(BookMenuHitKind.Item, slot), Hit(BookMenuLayout.ItemCell(canvas, slot).Center, BookMenuTab.Study));
            for (var row = 0; row < BookMenuLayout.SpellRows; row++)
                Assert.Equal(new BookMenuHit(BookMenuHitKind.Spell, row), Hit(BookMenuLayout.SpellRow(canvas, row).Center, BookMenuTab.Spells));
            Assert.Equal(BookMenuHitKind.Rename, Hit(BookMenuLayout.RenameButton(canvas).Center, BookMenuTab.Spells).Kind);
            // The facing page takes a dropped item; outside the book nothing is hit
            Assert.Equal(BookMenuHitKind.StudyPlate, Hit(BookMenuLayout.RightPage(canvas).Center, BookMenuTab.Study).Kind);
            Assert.Equal(BookMenuHitKind.None, Hit(new Vector2(2f, canvas.Y - 2f), BookMenuTab.Study).Kind);
            // The book and its tabs fit the canvas
            var book = BookMenuLayout.Book(canvas);
            Assert.True(book.Left >= 0f && book.Right <= canvas.X && book.Bottom <= canvas.Y);
            Assert.True(BookMenuLayout.Tab(canvas, 0).Top >= 0f);
        }
    }

    [Fact]
    public void ScrollingStopsAtTheEndsOfTheLists()
    {
        var shown = BookMenuLayout.ItemColumns * BookMenuLayout.ItemRows;
        Assert.Equal(0, BookMenuLayout.ClampItemRow(5, shown));
        Assert.Equal(0, BookMenuLayout.ClampItemRow(-3, shown * 3));
        var last = BookMenuLayout.ClampItemRow(int.MaxValue, shown + 1);
        Assert.True((last + BookMenuLayout.ItemRows) * BookMenuLayout.ItemColumns >= shown + 1);
        Assert.Equal(0, BookMenuLayout.ClampSpellRow(4, BookMenuLayout.SpellRows));
        Assert.Equal(3, BookMenuLayout.ClampSpellRow(99, BookMenuLayout.SpellRows + 3));
    }

    // A study that has scanned made-up things: "n:<aspect id>" carries that aspect
    private static ArcanaStudy MadeUp() => new(Catalog, thing =>
        thing.Split(':') is [_, var id] && Catalog.TryGet(id) is { } aspect ? [new AspectAmount(aspect, 1, 1)] : []);

    private static void Learn(ArcanaStudy study, ArcanaAspect aspect)
    {
        for (var i = 0; i < aspect.Studies; i++) study.Scan($"{i}:{aspect.Id}");
        Assert.True(study.Knows(aspect, 1));
    }

    private static string Text(ArcanaStudy study, ArcanaAspect aspect) =>
        string.Join("\n", BookAspectNotes.Describe(study, Catalog, aspect).Select(line => line.Text));

    [Fact]
    public void AnAspectsPageNeverTellsMoreThanTheStudyHasEarned()
    {
        var study = MadeUp();
        var aspect = Catalog.Base.First(a => a.Opposite != null && a.Studies > 1);
        var opposite = aspect.Opposite!;

        // Unknown: a hint, not its name or its text
        Assert.Equal(AspectStage.Unknown, BookAspectNotes.Stage(study, aspect));
        Assert.DoesNotContain(aspect.Name, Text(study, aspect));
        Assert.DoesNotContain(aspect.Description, Text(study, aspect));

        // In progress: its name and how far, not its text
        study.Scan("0:" + aspect.Id);
        Assert.Equal(AspectStage.InProgress, BookAspectNotes.Stage(study, aspect));
        Assert.Contains(aspect.Name, Text(study, aspect));
        Assert.Contains($"1 of {aspect.Studies}", Text(study, aspect));
        Assert.DoesNotContain(aspect.Description, Text(study, aspect));

        // Learned: its text, but its opposite only once that is learned too
        Learn(study, aspect);
        Assert.Equal(AspectStage.Learned, BookAspectNotes.Stage(study, aspect));
        Assert.Contains(aspect.Description, Text(study, aspect));
        Assert.DoesNotContain(opposite.Name, Text(study, aspect));
        Learn(study, opposite);
        Assert.Contains(opposite.Name, Text(study, aspect));
    }

    [Fact]
    public void AFusionIsNamedOnlyOnceBothItsAspectsAreLearned()
    {
        var study = MadeUp();
        var fused = Catalog.Fused[0];
        var (first, second) = fused.Parents!.Value;
        Assert.Equal(AspectStage.Unknown, BookAspectNotes.Stage(study, fused));

        Learn(study, first);
        Assert.Equal(AspectStage.InProgress, BookAspectNotes.Stage(study, fused));
        Assert.DoesNotContain(fused.Name, Text(study, first));

        Learn(study, second);
        Assert.Equal(AspectStage.Learned, BookAspectNotes.Stage(study, fused));
        Assert.Contains(fused.Name, Text(study, first));
        Assert.Contains(fused.Name, Text(study, second));
        Assert.Contains(first.Name, Text(study, fused));
    }
}
