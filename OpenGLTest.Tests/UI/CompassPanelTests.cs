using System.Linq;
using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.CompassPanel;
using Xunit;

namespace VoxelEngine.Tests.UI;

/// <summary>The compass's panel: a click on a row flips that kind and no other, one beside the panel closes it, and every
/// row fits it on the smallest canvas.</summary>
[Collection("Game settings")]
public sealed class CompassPanelTests
{
    private static readonly Vector2 Canvas = UiCanvas.ReferenceSize;

    public CompassPanelTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AClickOnARowFlipsItsKindAlone()
    {
        try
        {
            GameSettings.ResetToDefaults();
            var view = new CompassPanelView();
            view.Open();
            var rows = view.Kinds.Count;
            var row = CompassPanelLayout.Row(Canvas, rows, 2);

            Assert.True(view.Click(CompassPanelLayout.Switch(row).Center, Canvas));
            Assert.Equal(view.Kinds[2].Key, Assert.Single(GameSettings.HiddenCompassKinds));
            Assert.True(view.Click(new Vector2(row.Left + 5f, row.Center.Y), Canvas));
            Assert.Empty(GameSettings.HiddenCompassKinds);

            // The title does nothing; a click beside the panel closes it
            Assert.False(view.Click(CompassPanelLayout.Title(Canvas, rows).Center, Canvas));
            Assert.True(view.IsOpen);
            Assert.False(view.Click(Vector2.Zero, Canvas));
            Assert.False(view.IsOpen);
            Assert.Empty(GameSettings.HiddenCompassKinds);
        }
        finally
        {
            GameSettings.ResetToDefaults();
        }
    }

    [Fact]
    public void EveryRowLiesInThePanelClearOfTheOthersAndTheHint()
    {
        var view = new CompassPanelView();
        view.Open();
        var count = view.Kinds.Count;
        var panel = CompassPanelLayout.Panel(Canvas, count);
        var rows = Enumerable.Range(0, count).Select(i => CompassPanelLayout.Row(Canvas, count, i)).ToArray();

        Assert.True(panel.Top >= 0f && panel.Bottom <= Canvas.Y);
        for (var i = 0; i < count; i++)
        {
            Assert.True(rows[i].Left > panel.Left && rows[i].Right < panel.Right);
            Assert.True(rows[i].Top >= (i == 0 ? CompassPanelLayout.Title(Canvas, count).Bottom : rows[i - 1].Bottom));
            Assert.Equal(i, CompassPanelLayout.RowAt(rows[i].Center, Canvas, count));
        }
        var hint = CompassPanelLayout.Hint(Canvas, count);
        Assert.True(rows[^1].Bottom <= hint.Top && hint.Bottom < panel.Bottom);
    }
}
