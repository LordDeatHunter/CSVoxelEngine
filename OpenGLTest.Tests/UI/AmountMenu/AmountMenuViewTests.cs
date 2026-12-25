using System.Numerics;
using VoxelEngine.UI.AmountMenu;
using Xunit;

namespace VoxelEngine.Tests.UI.AmountMenu;

/// <summary>The "how many?" popup's count rules: always within one and what is there, typed digits clamped, a shrinking
/// total pulling the count down and closing the popup at nothing, and the popup kept on the canvas beside its anchor.</summary>
public sealed class AmountMenuViewTests
{
    private static AmountMenuView Opened(int available)
    {
        var view = new AmountMenuView();
        view.Open(AmountPurpose.Take, 1, 0, available, Vector2.Zero);
        return view;
    }

    [Fact]
    public void ItOpensOnEverythingAndNeverOnNothing()
    {
        Assert.Equal(40, Opened(40).Count);
        var none = new AmountMenuView();
        none.Open(AmountPurpose.Throw, 1, -1, 0, Vector2.Zero);
        Assert.False(none.IsOpen);
    }

    [Fact]
    public void EverySetIsClampedToOneAndTheTotal()
    {
        var view = Opened(40);
        view.Set(0);
        Assert.Equal(1, view.Count);
        view.Step(-3);
        Assert.Equal(1, view.Count);
        view.Set(1000);
        Assert.Equal(40, view.Count);
        view.Step(5);
        Assert.Equal(40, view.Count);
        Assert.InRange(view.Half, 1, 40);
        Assert.InRange(Opened(1).Half, 1, 1);
    }

    [Fact]
    public void TypedDigitsReplaceTheShownCountThenBuildUpAndAreClamped()
    {
        var view = Opened(40);
        view.Type('1');
        Assert.Equal(1, view.Count);
        view.Type('2');
        Assert.Equal(12, view.Count);
        view.Type('x');
        Assert.Equal(12, view.Count);
        view.Type('9');
        Assert.Equal(40, view.Count);
        Assert.Equal("40", view.Text);

        view.Erase();
        view.Erase();
        Assert.Equal("", view.Text);
        Assert.Equal(1, view.Count);
        view.Type('0');
        Assert.Equal(1, view.Count);
    }

    [Fact]
    public void TheSliderSpansOneToTheTotal()
    {
        var view = Opened(40);
        view.SetFraction(0f);
        Assert.Equal(1, view.Count);
        view.SetFraction(1f);
        Assert.Equal(40, view.Count);
        view.SetFraction(-2f);
        Assert.Equal(1, view.Count);
        view.Set(17);
        view.SetFraction(view.Fraction);
        Assert.Equal(17, view.Count);
    }

    [Fact]
    public void AShrinkingTotalPullsTheCountDownAndNothingLeftCloses()
    {
        var view = Opened(40);
        Assert.True(view.SetAvailable(25));
        Assert.Equal(25, view.Count);
        view.Set(10);
        Assert.True(view.SetAvailable(30));
        Assert.Equal(10, view.Count);
        Assert.False(view.SetAvailable(0));
        Assert.False(view.IsOpen);
    }

    [Theory]
    [InlineData(10f, 10f)]
    [InlineData(1270f, 10f)]
    [InlineData(10f, 710f)]
    [InlineData(1270f, 710f)]
    [InlineData(640f, 360f)]
    public void ThePopupStaysOnTheCanvasAndOffItsAnchor(float x, float y)
    {
        var canvas = new Vector2(1280f, 720f);
        var anchor = new Vector2(x, y);
        var panel = AmountMenuLayout.Panel(anchor, canvas);
        Assert.True(panel.Left >= 0f && panel.Top >= 0f && panel.Right <= canvas.X && panel.Bottom <= canvas.Y);
        Assert.False(panel.Contains(anchor));
        Assert.Equal(AmountMenuHit.Confirm, AmountMenuLayout.HitAt(AmountMenuLayout.ConfirmButton(anchor, canvas).Center, anchor, canvas));
        Assert.Equal(AmountMenuHit.Slider, AmountMenuLayout.HitAt(AmountMenuLayout.SliderTrack(anchor, canvas).Center, anchor, canvas));
        Assert.Equal(AmountMenuHit.Outside, AmountMenuLayout.HitAt(anchor, anchor, canvas));
        Assert.True(AmountMenuLayout.Hint(anchor, canvas).Bottom <= panel.Bottom);
    }

    [Fact]
    public void ShiftMovesTheWholeStackCtrlAsksAndShiftWinsOverBoth()
    {
        Assert.Equal(StackShare.One, StackShares.Of(shift: false, ctrl: false));
        Assert.Equal(StackShare.All, StackShares.Of(shift: true, ctrl: false));
        Assert.Equal(StackShare.Ask, StackShares.Of(shift: false, ctrl: true));
        Assert.Equal(StackShare.All, StackShares.Of(shift: true, ctrl: true));
    }
}
