using System.Linq;
using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>The settings page's tabs of two columns of section cards (<see cref="SettingsLayout"/>).</summary>
public sealed class SettingsLayoutTests
{
    private static readonly Vector2[] Screens = [UiCanvas.ReferenceSize, new(2560f, 1080f), new(1920f, 1440f)];

    [Fact]
    public void EverySectionIsPlacedOnceAndEveryRowBelongsToOne()
    {
        var placed = SettingsRows.Sections;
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
            var tabsBottom = SettingsLayout.TabRect(0, screen).Bottom;
            foreach (var section in SettingsRows.Sections)
            {
                var card = SettingsLayout.SectionRect(section, screen);
                Assert.True(card.Left >= panel.Left && card.Right <= panel.Right, section);
                Assert.True(card.Top >= tabsBottom && card.Bottom <= backTop, section);
                foreach (var row in SettingsRows.RowsInSection(section))
                {
                    var r = SettingsLayout.RowRect(row, screen);
                    Assert.True(r.Top >= card.Top && r.Bottom <= card.Bottom && r.Left >= card.Left && r.Right <= card.Right);
                }
            }
        }
    }

    // The tab a row is shown on
    private static int TabOf(int row) => SettingsRows.TabOf(SettingsRows.All[row].Section);

    [Fact]
    public void NoTwoRowsOfATabOverlapAndEachRowsControlHitsThatRowOnlyOnItsTab()
    {
        var screen = UiCanvas.ReferenceSize;
        for (var a = 0; a < SettingsRows.All.Length; a++)
        {
            var center = SettingsLayout.ControlRect(a, screen).Center;
            Assert.Equal(a, SettingsLayout.HitAt(center, screen, TabOf(a)).Row);
            for (var tab = 0; tab < SettingsRows.Tabs.Length; tab++)
                if (tab != TabOf(a))
                    Assert.NotEqual(a, SettingsLayout.HitAt(center, screen, tab).Row);
            for (var b = a + 1; b < SettingsRows.All.Length; b++)
            {
                if (TabOf(a) != TabOf(b)) continue;
                var ra = SettingsLayout.RowRect(a, screen);
                var rb = SettingsLayout.RowRect(b, screen);
                Assert.False(ra.Left < rb.Right && rb.Left < ra.Right && ra.Top < rb.Bottom && rb.Top < ra.Bottom);
            }
        }
        Assert.Equal(SettingsHitKind.Back, SettingsLayout.HitAt(SettingsLayout.BackCenter(screen), screen, 0).Kind);
    }

    [Fact]
    public void EachTabChipSwitchesToItsTab()
    {
        var screen = UiCanvas.ReferenceSize;
        for (var tab = 0; tab < SettingsRows.Tabs.Length; tab++)
        {
            var hit = SettingsLayout.HitAt(SettingsLayout.TabRect(tab, screen).Center, screen, 0);
            Assert.Equal(SettingsHitKind.Tab, hit.Kind);
            Assert.Equal(tab, hit.Row);
        }
    }

    [Fact]
    public void ASliderClickReadsItsPlaceAlongTheTrack()
    {
        var screen = UiCanvas.ReferenceSize;
        var row = System.Array.FindIndex(SettingsRows.All, r => r is SliderRow);
        var tab = TabOf(row);
        var track = SettingsLayout.TrackRect(row, screen);
        var y = track.Center.Y;
        Assert.Equal(0f, SettingsLayout.HitAt(new Vector2(track.Left - 3f, y), screen, tab).Fraction);
        Assert.Equal(1f, SettingsLayout.HitAt(new Vector2(track.Right + 3f, y), screen, tab).Fraction);
        var quarter = SettingsLayout.HitAt(new Vector2(track.Left + track.Size.X * 0.25f, y), screen, tab).Fraction;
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
            var hit = SettingsLayout.HitAt(p, screen, TabOf(row));
            Assert.Equal(SettingsHitKind.Options, hit.Kind);
            return SettingsLayout.OptionStep(hit.Fraction, hit.Row, screen);
        }
        Assert.Equal(-1, StepAt(previous.Center));
        Assert.Equal(1, StepAt(next.Center));
        Assert.Equal(1, StepAt(SettingsLayout.ControlRect(row, screen).Center));
        Assert.Equal(1, StepAt(new Vector2(SettingsLayout.LabelLeft(row, screen) + 4f, previous.Center.Y)));
    }
}
