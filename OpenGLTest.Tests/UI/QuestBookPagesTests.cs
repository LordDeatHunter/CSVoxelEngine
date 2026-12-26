using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.UI.Quests;
using Xunit;
using static VoxelEngine.Tests.Support.QuestFixtures;

namespace VoxelEngine.Tests.UI;

/// <summary>The quest book's pages: a gateway leads from one of its pages to the other, every way to a quest opens its page
/// on it, each page keeps its own view, the pages' tallies add up to the book's, and a page is marked until its new quests
/// have been seen.</summary>
public class QuestBookPagesTests
{
    private static readonly Vector2 Canvas = new(1920, 1080);

    // "gate" belongs to page one and stands on page two, where "child" follows it; "root" and "far" stand on one page each
    private static QuestBook TwoPages() => PagedBook(["one", "two"],
        Quest("root", null, Break("dirt")).On("one", -3, 0),
        Quest("gate", null, Break("stone")).On("one", 0, 0).On("two", 6, 2),
        Quest("child", ["gate"], Break("dirt")).On("two", 8, 2),
        Quest("far", null, Break("dirt")).On("two", 20, 9));

    private static QuestBookView Opened(QuestLog log, QuestViewData? data = null)
    {
        var view = new QuestBookView();
        view.Open(data ?? new QuestViewData(), log, Canvas);
        return view;
    }

    private static Vector2 NodeCenter(QuestBookView view, QuestType quest) =>
        QuestBookLayout.ToCanvas(quest.PlaceOn(view.Page)!.Value, view.Camera, Canvas);

    private static void AssertInFocus(QuestBookView view, QuestType quest, int pages)
    {
        Assert.Same(quest, view.Selected);
        Assert.True(Vector2.Distance(QuestBookLayout.Focus(Canvas, pages), NodeCenter(view, quest)) < 0.01f);
    }

    [Fact]
    public void ClickingAGatewayOpensItsOtherPageOnItAndClickingItThereLeadsBack()
    {
        var book = TwoPages();
        var view = Opened(new QuestLog(book));
        var gate = book.Of("gate");

        view.Click(gate, Canvas);
        Assert.Equal(1, view.Page);
        AssertInFocus(view, gate, book.Pages.Count);

        view.Click(gate, Canvas);
        Assert.Equal(0, view.Page);
        AssertInFocus(view, gate, book.Pages.Count);
    }

    [Fact]
    public void ClickingAnyOtherQuestShowsItsDetailsWhereItIs()
    {
        var book = TwoPages();
        var view = Opened(new QuestLog(book));
        var before = NodeCenter(view, book.Of("root"));

        view.Click(book.Of("root"), Canvas);
        Assert.Equal((0, before), (view.Page, NodeCenter(view, book.Of("root"))));
        Assert.Same(book.Of("root"), view.Selected);

        view.Click(null, Canvas);
        Assert.Null(view.Selected);
    }

    [Fact]
    public void GoingToAQuestOpensItsPageButStaysWhereAGatewayAlreadyStands()
    {
        var book = TwoPages();
        var view = Opened(new QuestLog(book));

        view.GoTo(book.Of("far"), Canvas);
        Assert.Equal(1, view.Page);
        AssertInFocus(view, book.Of("far"), book.Pages.Count);

        view.GoTo(book.Of("gate"), Canvas);
        Assert.Equal(1, view.Page);
        AssertInFocus(view, book.Of("gate"), book.Pages.Count);
    }

    [Fact]
    public void EveryPageKeepsItsOwnViewAndTheBookReopensOnTheOpenOne()
    {
        var log = new QuestLog(TwoPages());
        var data = new QuestViewData();
        var view = Opened(log, data);
        QuestBookLayout.ZoomAbout(view.Camera, new Vector2(300, 200), Canvas, 0.8f);
        var first = (view.Camera.PanX, view.Camera.PanY, view.Camera.Zoom);

        view.ShowPage(1, Canvas);
        QuestBookLayout.ZoomAbout(view.Camera, new Vector2(900, 700), Canvas, 0.6f);
        var second = (view.Camera.PanX, view.Camera.PanY, view.Camera.Zoom);
        view.ShowPage(0, Canvas);
        Assert.Equal(first, (view.Camera.PanX, view.Camera.PanY, view.Camera.Zoom));

        view.ShowPage(1, Canvas);
        view.Close();
        var saved = JsonSerializer.Deserialize<QuestViewData>(JsonSerializer.Serialize(data, PlayerSaveCodec.Options), PlayerSaveCodec.Options);
        var reopened = Opened(log, saved);
        Assert.Equal(1, reopened.Page);
        Assert.Equal(second, (reopened.Camera.PanX, reopened.Camera.PanY, reopened.Camera.Zoom));
    }

    [Fact]
    public void ASaveFromBeforeThePagesKeepsItsEquippedQuestAndABrokenViewIsDropped()
    {
        var old = JsonSerializer.Deserialize<QuestViewData>(
            """{ "PanX": 40, "PanY": 7, "Zoom": 2, "Equipped": "root", "Pages": { "one": { "Zoom": 0 }, "two": { "Zoom": 1.5 } } }""",
            PlayerSaveCodec.Options)!;

        old.DropBrokenPages();

        Assert.Equal("root", old.Equipped);
        Assert.Equal(["two"], old.Pages!.Keys.ToArray());
    }

    [Fact]
    public void AGatewayIsCountedOnceSoThePagesAddUpToTheBook()
    {
        var book = TwoPages();
        var log = new QuestLog(book);
        log.OnBroke(Id("stone"));
        Assert.True(log.IsComplete(book.Of("gate")));

        var tallies = book.Pages.Select(p => QuestPageStatus.Tally(log, p.Index)).ToList();

        Assert.Equal(book.Quests.Count, tallies.Sum(t => t.Total));
        Assert.Equal(book.Quests.Count(log.IsComplete), tallies.Sum(t => t.Done));
        Assert.Equal(1, tallies[book.Of("gate").Page].Done);
    }

    [Fact]
    public void APageIsMarkedUntilItsNewQuestsHaveBeenSeenAndAgainWhenOneUnlocks()
    {
        var book = TwoPages();
        var log = new QuestLog(book);
        var data = new QuestViewData();
        var view = Opened(log, data);
        Assert.False(QuestPageStatus.HasNew(log, data, 0));
        Assert.True(QuestPageStatus.HasNew(log, data, 1));
        Assert.True(view.IsFresh(book.Of("root")));

        view.ShowPage(1, Canvas);
        Assert.False(QuestPageStatus.HasNew(log, data, 1));
        view.ShowPage(0, Canvas);
        Assert.False(view.IsFresh(book.Of("root")));

        log.OnBroke(Id("stone"));
        view.MarkSeen();
        Assert.True(QuestPageStatus.HasNew(log, data, 1));
        view.ShowPage(1, Canvas);
        Assert.True(view.IsFresh(book.Of("child")));
        Assert.False(QuestPageStatus.HasNew(log, data, 1));
    }

    [Fact]
    public void EveryRowOfThePageListIsHitAsItsOwnPageAndTheKeysGoAround()
    {
        const int count = 4;
        var list = QuestBookLayout.Pages(count);
        for (var i = 0; i < count; i++) Assert.Equal(i, list.RowAt(list.Row(i).Center));
        Assert.Null(list.RowAt(QuestBookLayout.Tracked(count).Center));
        Assert.Null(list.RowAt(QuestBookLayout.Focus(Canvas, count)));

        var visited = new HashSet<int>();
        var page = 0;
        for (var i = 0; i < count; i++)
        {
            page = QuestPageList.Stepped(page, 1, count);
            visited.Add(page);
        }
        Assert.Equal(count, visited.Count);
        Assert.Equal(count - 1, QuestPageList.Stepped(0, -1, count));
    }
}
