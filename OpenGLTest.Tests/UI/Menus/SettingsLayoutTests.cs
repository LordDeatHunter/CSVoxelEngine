using System.Linq;
using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>The settings page's two columns of section cards (<see cref="SettingsLayout"/>).</summary>
public sealed class SettingsLayoutTests
{
    private static readonly Vector2[] Screens = [UiCanvas.ReferenceSize, new(2560f, 1080f), new(1920f, 1440f)];

    [Fact]
    public void EverySectionIsPlacedOnceAndEveryRowBelongsToOne()
    {
        var placed = SettingsRows.Columns.SelectMany(c => c).ToArray();
        Assert.Equal(placed.Length, placed.Distinct().Count());
        foreach (var row in SettingsRows.All)
            Assert.Contains(row.Section, placed);
    }

    [Fact]
    public void ACardsRowsSitInsideItAndTheCardsInsideThePanelAboveBack()
    {
        foreach (var screen in Screens)
        {
            var panel = SettingsLayout.Panel(screen);
            var backTop = SettingsLayout.BackCenter(screen).Y - SettingsLayout.BackSize.Y * 0.5f;
            foreach (var section in SettingsRows.Columns.SelectMany(c => c))
            {
                var card = SettingsLayout.SectionRect(section, screen);
                Assert.True(card.Left >= panel.Left && card.Right <= panel.Right, section);
                Assert.True(card.Top >= panel.Top && card.Bottom <= backTop, section);
                foreach (var row in SettingsRows.RowsInSection(section))
                {
                    var r = SettingsLayout.RowRect(row, screen);
                    Assert.True(r.Top >= card.Top && r.Bottom <= card.Bottom && r.Left >= card.Left && r.Right <= card.Right);
                }
            }
        }
    }

    [Fact]
    public void NoTwoRowsOverlapAndEachRowsMiddleHitsThatRow()
    {
        var screen = UiCanvas.ReferenceSize;
        for (var a = 0; a < SettingsRows.All.Length; a++)
        {
            var hit = SettingsLayout.HitAt(SettingsLayout.RowRect(a, screen).Center, screen);
            Assert.Equal(a, hit.Row);
            for (var b = a + 1; b < SettingsRows.All.Length; b++)
            {
                var ra = SettingsLayout.RowRect(a, screen);
                var rb = SettingsLayout.RowRect(b, screen);
                Assert.False(ra.Left < rb.Right && rb.Left < ra.Right && ra.Top < rb.Bottom && rb.Top < ra.Bottom);
            }
        }
        Assert.Equal(SettingsHitKind.Back, SettingsLayout.HitAt(SettingsLayout.BackCenter(screen), screen).Kind);
    }

    [Fact]
    public void ASliderClickReadsItsPlaceAlongTheTrack()
    {
        var screen = UiCanvas.ReferenceSize;
        var row = System.Array.FindIndex(SettingsRows.All, r => r is SliderRow);
        var track = SettingsLayout.TrackRect(row, screen);
        var y = track.Center.Y;
        Assert.Equal(0f, SettingsLayout.HitAt(new Vector2(track.Left - 3f, y), screen).Fraction);
        Assert.Equal(1f, SettingsLayout.HitAt(new Vector2(track.Right + 3f, y), screen).Fraction);
        var quarter = SettingsLayout.HitAt(new Vector2(track.Left + track.Size.X * 0.25f, y), screen).Fraction;
        Assert.Equal(0.25f, quarter, 3);
    }

    [Fact]
    public void AnOptionsRowStepsBackOnItsLeftArrowAndForwardElsewhere()
    {
        var screen = UiCanvas.ReferenceSize;
        var row = System.Array.FindIndex(SettingsRows.All, r => r is OptionsRow);
        var (previous, next) = SettingsLayout.ArrowRects(row, screen);
        int StepAt(Vector2 p)
        {
            var hit = SettingsLayout.HitAt(p, screen);
            Assert.Equal(SettingsHitKind.Options, hit.Kind);
            return SettingsLayout.OptionStep(hit.Fraction, hit.Row, screen);
        }
        Assert.Equal(-1, StepAt(previous.Center));
        Assert.Equal(1, StepAt(next.Center));
        Assert.Equal(1, StepAt(SettingsLayout.ControlRect(row, screen).Center));
        Assert.Equal(1, StepAt(new Vector2(SettingsLayout.LabelLeft(row, screen) + 4f, previous.Center.Y)));
    }
}
