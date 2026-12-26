using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Saves;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Widgets;
using Xunit;
using static VoxelEngine.Tests.Support.QuestFixtures;

namespace VoxelEngine.Tests.Content;

/// <summary>The shipped quest pages can be read: on every page the nodes stand apart, no line runs through a node it does
/// not belong to or across another line, and the labels are clear of both. Everything is measured as the book draws it at
/// zoom 1, a gateway at its larger size.</summary>
public class QuestPageLayoutTests
{
    // The least air between two things, in canvas units at zoom 1
    private const float Air = 6f;
    private static readonly QuestPageView Camera = new();
    private static readonly Vector2 Canvas = new(1920, 1080);

    private sealed record Node(QuestType Quest, Vector2 Center, float Radius);

    private sealed record Line(QuestType Parent, QuestType Child, Vector2 From, Vector2 To);

    private static Vector2 At(Vector2 grid) => QuestBookLayout.ToCanvas(grid, Camera, Canvas);

    private static List<Node> NodesOn(QuestBook book, int page) =>
        [.. book.Quests.Where(q => q.PlaceOn(page) != null)
            .Select(q => new Node(q, At(q.PlaceOn(page)!.Value), QuestBookLayout.NodeSize(Camera, q) * 0.5f))];

    private static List<Line> LinesOn(QuestBook book, int page) =>
        [.. from child in book.Quests
            from parent in child.Parents.Select(p => book.Quests[p])
            where child.PlaceOn(page) != null && parent.PlaceOn(page) != null
            select new Line(parent, child, At(parent.PlaceOn(page)!.Value), At(child.PlaceOn(page)!.Value))];

    private static UiRect BoundsOf(QuestLabel label)
    {
        var cap = QuestLabelStyle.CapHeight(label.Size);
        var lines = label.Text.Split('\n');
        var width = lines.Max(line => UiFonts.DisplayWidth(line, UiFonts.Display.ScaleForCapHeight(cap)));
        return new UiRect(At(label.Position), new Vector2(width, (lines.Length - 1) * QuestLabelStyle.LineStep(cap) + cap));
    }

    private static float DistanceToLine(Vector2 point, Line line)
    {
        var along = line.To - line.From;
        var t = Math.Clamp(Vector2.Dot(point - line.From, along) / along.LengthSquared(), 0f, 1f);
        return Vector2.Distance(point, line.From + along * t);
    }

    private static float DistanceToBox(Vector2 point, UiRect box) =>
        Vector2.Distance(point, Vector2.Clamp(point, box.Center - box.Size * 0.5f, box.Center + box.Size * 0.5f));

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    // Two lines with no quest in common that pass through each other
    private static bool Crosses(Line a, Line b)
    {
        if (a.Parent == b.Parent || a.Parent == b.Child || a.Child == b.Parent || a.Child == b.Child) return false;
        var (u, v) = (a.To - a.From, b.To - b.From);
        return Cross(u, b.From - a.From) * Cross(u, b.To - a.From) < 0f && Cross(v, a.From - b.From) * Cross(v, a.To - b.From) < 0f;
    }

    private static void AssertNone(IEnumerable<string> problems) => Assert.Equal("", string.Join("\n", problems));

    [Fact]
    public void EveryParentStandsOnItsChildsOwnPage()
    {
        var book = Shipped();

        AssertNone(from child in book.Quests
            from parent in child.Parents.Select(p => book.Quests[p])
            where parent.PlaceOn(child.Page) == null
            select $"{child.Id} on {book.Pages[child.Page].Id}: its parent {parent.Id} is not there");
        Assert.All(book.Pages, page => Assert.Contains(book.Quests, q => q.Page == page.Index));
    }

    [Fact]
    public void NoTwoNodesOfAPageTouch()
    {
        var book = Shipped();

        AssertNone(from page in book.Pages
            let nodes = NodesOn(book, page.Index)
            from a in nodes
            from b in nodes
            where a.Quest.Index < b.Quest.Index && Vector2.Distance(a.Center, b.Center) < a.Radius + b.Radius + Air
            select $"{page.Id}: {a.Quest.Id} and {b.Quest.Id}");
    }

    [Fact]
    public void NoLineRunsThroughANodeThatIsNotItsOwn()
    {
        var book = Shipped();

        AssertNone(from page in book.Pages
            let nodes = NodesOn(book, page.Index)
            from line in LinesOn(book, page.Index)
            from node in nodes
            where node.Quest != line.Parent && node.Quest != line.Child && DistanceToLine(node.Center, line) < node.Radius + Air
            select $"{page.Id}: {line.Parent.Id} to {line.Child.Id} through {node.Quest.Id}");
    }

    [Fact]
    public void NoTwoLinesOfAPageCross()
    {
        var book = Shipped();

        AssertNone(from page in book.Pages
            let lines = LinesOn(book, page.Index)
            from i in Enumerable.Range(0, lines.Count)
            from j in Enumerable.Range(0, i)
            where Crosses(lines[i], lines[j])
            select $"{page.Id}: {lines[i].Parent.Id} to {lines[i].Child.Id} and {lines[j].Parent.Id} to {lines[j].Child.Id}");
    }

    [Fact]
    public void LabelsAreClearOfEveryNodeAndLine()
    {
        var book = Shipped();
        Assert.NotEmpty(book.Labels);

        foreach (var label in book.Labels)
        {
            var box = BoundsOf(label);
            AssertNone(from node in NodesOn(book, label.Page)
                where DistanceToBox(node.Center, box) < node.Radius + Air
                select $"{label.Id} on {node.Quest.Id}");
            // Sampled closer together than the text is tall, so a line cannot slip through
            AssertNone(from line in LinesOn(book, label.Page)
                where Enumerable.Range(0, 201).Any(i => DistanceToBox(Vector2.Lerp(line.From, line.To, i / 200f), box) < Air)
                select $"{label.Id} on the line {line.Parent.Id} to {line.Child.Id}");
        }
    }

    [Fact]
    public void APageOpenedForTheFirstTimeShowsAllOfIt()
    {
        var book = Shipped();
        var room = QuestBookLayout.GraphRoom(Canvas, book.Pages.Count);

        foreach (var page in book.Pages)
        {
            var places = book.Quests.Select(q => q.PlaceOn(page.Index)).OfType<Vector2>().ToList();
            var view = QuestBookLayout.Framed(places, room, Canvas, QuestConfig.FrameMaxZoom);
            Assert.All(places, place => Assert.True(room.Contains(QuestBookLayout.ToCanvas(place, view, Canvas)), $"{page.Id} {place}"));
        }
    }
}
