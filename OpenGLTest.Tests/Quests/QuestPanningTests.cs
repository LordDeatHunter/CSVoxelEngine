using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.UI.Quests;
using Xunit;
using static VoxelEngine.Tests.Support.QuestFixtures;

namespace VoxelEngine.Tests.Quests;

/// <summary>How far a page of the quest book pans: its outermost quests can be brought to the edge of the canvas and never
/// lost past it, by a drag, a zoom or a smaller window, on a page with one quest as on a wide one.</summary>
public class QuestPanningTests
{
    private static readonly Vector2 Canvas = new(1920f, 1080f);
    private const float Tolerance = 0.5f;

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(-1f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(0f, -1f)]
    public void APageStopsWithItsQuestsAtTheEdge(float x, float y)
    {
        foreach (var book in new[] { Book(At("west", -12f, 3f), At("east", 30f, 9f)), Book(At("alone", 5f, -40f)) })
        {
            var log = new QuestLog(book);
            var view = new QuestBookView();
            view.Open(new QuestViewData(), log, Canvas);
            view.BeginPress(Canvas * 0.5f);
            view.TrackPress(Canvas * 0.5f + new Vector2(x, y) * 1e5f, Canvas);
            AssertAtEdge(log, view, Canvas);
            var held = view.Camera.PanX + view.Camera.PanY;
            view.EndPress();
            view.KeepInSight(Canvas);
            Assert.Equal(held, view.Camera.PanX + view.Camera.PanY, Tolerance);

            view.ZoomAbout(Canvas * new Vector2(0.9f, 0.1f), Canvas, 3f);
            AssertInSight(log, view, Canvas);
            view.KeepInSight(Canvas * 0.4f);
            AssertInSight(log, view, Canvas * 0.4f);
        }

        static QuestDefinition At(string id, float gridX, float gridY)
        {
            var quest = Quest(id, null, Break("dirt"));
            quest.Pos = [gridX, gridY];
            return quest;
        }

        // The quests' box on the canvas
        static (Vector2 Min, Vector2 Max) Shown(QuestLog log, QuestBookView view, Vector2 canvas)
        {
            var box = QuestBookLayout.PageBox(log, view.Page);
            return (QuestBookLayout.ToCanvas(box.Min, view.Camera, canvas), QuestBookLayout.ToCanvas(box.Max, view.Camera, canvas));
        }

        static void AssertInSight(QuestLog log, QuestBookView view, Vector2 canvas)
        {
            var (min, max) = Shown(log, view, canvas);
            Assert.True(max.X >= -Tolerance && max.Y >= -Tolerance, $"lost over the left or top: {max}");
            Assert.True(min.X <= canvas.X + Tolerance && min.Y <= canvas.Y + Tolerance, $"lost over the right or bottom: {min}");
        }

        void AssertAtEdge(QuestLog log, QuestBookView view, Vector2 canvas)
        {
            AssertInSight(log, view, canvas);
            var (min, max) = Shown(log, view, canvas);
            var gap = x > 0f ? canvas.X - min.X : x < 0f ? max.X : y > 0f ? canvas.Y - min.Y : max.Y;
            Assert.InRange(gap, -Tolerance, Tolerance);
        }
    }
}
