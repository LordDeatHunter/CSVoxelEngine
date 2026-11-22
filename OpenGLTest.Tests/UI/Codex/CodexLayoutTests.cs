using System.Numerics;
using VoxelEngine.UI.Codex;
using Xunit;

namespace VoxelEngine.Tests.UI.Codex;

/// <summary>
/// The codex screen's geometry (<see cref="CodexLayout"/>): a point on what is drawn hits exactly that, the
/// book takes everything else on it, and the right page's stage track and item tiles never overlap whatever
/// the aspect's stage count.
/// </summary>
public class CodexLayoutTests
{
    private static readonly Vector2 Canvas = new(1920f, 1080f);

    [Fact]
    public void EveryAspectRowAndStudyTileHitsItself()
    {
        for (var i = 0; i < CodexLayout.MaxAspectRows; i++)
            Assert.Equal(new CodexHit(CodexHitKind.Aspect, i),
                CodexLayout.HitAt(CodexLayout.AspectRect(i, Canvas).Center, Canvas, CodexLayout.MaxAspectRows, 0));
        for (var i = 0; i < CodexLayout.MaxStudyTiles; i++)
            Assert.Equal(new CodexHit(CodexHitKind.Item, i),
                CodexLayout.HitAt(CodexLayout.StudyTileRect(i, Canvas).Center, Canvas, 0, CodexLayout.MaxStudyTiles));
    }

    [Fact]
    public void OnlyWhatIsListedIsHitAndTheBookTakesTheRest()
    {
        var row = CodexLayout.AspectRect(2, Canvas).Center;
        var tile = CodexLayout.StudyTileRect(3, Canvas).Center;

        Assert.Equal(CodexHitKind.Book, CodexLayout.HitAt(row, Canvas, aspects: 2, rows: 0).Kind);
        Assert.Equal(CodexHitKind.Book, CodexLayout.HitAt(tile, Canvas, aspects: 0, rows: 3).Kind);
        Assert.Equal(CodexHitKind.Book, CodexLayout.HitAt(CodexLayout.PageOrigin(Canvas) + new Vector2(5f), Canvas, 9, 13).Kind);
        Assert.Equal(CodexHitKind.None, CodexLayout.HitAt(Vector2.Zero, Canvas, 9, 13).Kind);
        Assert.Equal(CodexHitKind.None, CodexLayout.HitAt(Canvas, Canvas, 9, 13).Kind);
    }

    [Fact]
    public void TheStudyStripFitsInsideTheBook()
    {
        var panel = CodexLayout.PanelRect(Canvas);
        for (var i = 0; i < CodexLayout.MaxStudyTiles; i++)
        {
            var tile = CodexLayout.StudyTileRect(i, Canvas);
            Assert.True(tile.Left >= panel.Left && tile.Right <= panel.Right && tile.Bottom <= panel.Bottom, $"tile {i}");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void TheStageTrackStaysOnThePageAndAboveTheItems(int stages)
    {
        var pageRight = CodexLayout.PageLeft(Canvas) + CodexLayout.PageWidth;
        var itemsTop = CodexLayout.AspectItemRect(0, Canvas, stages).Top;
        for (var i = 0; i < stages; i++)
        {
            var stage = CodexLayout.StageRect(i, stages, Canvas);
            Assert.True(stage.Left >= CodexLayout.PageLeft(Canvas) - 0.01f && stage.Right <= pageRight + 0.01f, $"stage {i}");
            Assert.True(stage.Bottom <= itemsTop, $"stage {i} runs into the items");
            for (var j = 0; j < i; j++)
            {
                var other = CodexLayout.StageRect(j, stages, Canvas);
                var apart = stage.Left >= other.Right || other.Left >= stage.Right
                    || stage.Top >= other.Bottom || other.Top >= stage.Bottom;
                Assert.True(apart, $"stages {j} and {i} overlap");
            }
        }
    }
}
