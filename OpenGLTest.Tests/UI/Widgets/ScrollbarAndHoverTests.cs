using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

/// <summary>The scrollbar's thumb (<see cref="ScrollbarLayout"/>) and the buttons' hover easing (<see cref="HoverTweens"/>).</summary>
public sealed class ScrollbarAndHoverTests
{
    private static readonly UiRect Track = UiRect.FromTopLeft(new Vector2(500f, 100f), new Vector2(10f, 400f));

    [Fact]
    public void AListThatFitsItsViewHasNoScrollbar()
    {
        Assert.Null(ScrollbarLayout.Thumb(Track, 300f, 400f, 0f));
        Assert.Null(ScrollbarLayout.Thumb(Track, 400f, 400f, 0f));
    }

    [Fact]
    public void TheThumbTravelsFromTheTopToTheBottomOfTheTrackAndStaysInside()
    {
        const float content = 2000f, view = 400f;
        var top = ScrollbarLayout.Thumb(Track, content, view, 0f)!.Value;
        var bottom = ScrollbarLayout.Thumb(Track, content, view, content - view)!.Value;
        Assert.Equal(Track.Top, top.Top, 3);
        Assert.Equal(Track.Bottom, bottom.Bottom, 3);
        var previous = top.Top;
        for (var offset = 0f; offset <= content; offset += 100f)
        {
            var thumb = ScrollbarLayout.Thumb(Track, content, view, offset)!.Value;
            Assert.True(thumb.Top >= Track.Top - 1e-3f && thumb.Bottom <= Track.Bottom + 1e-3f);
            Assert.True(thumb.Top >= previous - 1e-3f);
            previous = thumb.Top;
        }
    }

    [Fact]
    public void TheThumbShrinksWithMoreContentButNeverBelowItsMinimum()
    {
        var shorter = ScrollbarLayout.Thumb(Track, 800f, 400f, 0f)!.Value.Size.Y;
        var longer = ScrollbarLayout.Thumb(Track, 1600f, 400f, 0f)!.Value.Size.Y;
        var huge = ScrollbarLayout.Thumb(Track, 1e7f, 400f, 0f)!.Value.Size.Y;
        Assert.True(longer < shorter);
        Assert.Equal(UiConfig.ScrollThumbMinLength, huge, 3);
    }

    [Fact]
    public void OverflowSaysWhichEdgesHaveMoreBehindThem()
    {
        Assert.Equal((false, true), ScrollbarLayout.Overflow(1000f, 400f, 0f));
        Assert.Equal((true, true), ScrollbarLayout.Overflow(1000f, 400f, 300f));
        Assert.Equal((true, false), ScrollbarLayout.Overflow(1000f, 400f, 600f));
    }

    [Fact]
    public void AHoveredButtonEasesInOverTheEaseTimeAndBackOut()
    {
        var tweens = new HoverTweens();
        var rect = new UiRect(new Vector2(100f, 100f), new Vector2(200f, 50f));
        Assert.Equal(0f, tweens.Step(rect, hot: true, now: 0.0));
        var half = tweens.Step(rect, true, UiConfig.HoverEaseSeconds * 0.5);
        Assert.InRange(half, 0.01f, 0.99f);
        var full = tweens.Step(rect, true, UiConfig.HoverEaseSeconds * 1.1);
        Assert.Equal(1f, full);
        var leaving = tweens.Step(rect, false, UiConfig.HoverEaseSeconds * 1.6);
        Assert.InRange(leaving, 0.01f, 0.99f);
        Assert.Equal(0f, tweens.Step(rect, false, UiConfig.HoverEaseSeconds * 3.0));
    }

    [Fact]
    public void ALongGapBetweenFramesNeverJumpsAButtonAllTheWay()
    {
        var tweens = new HoverTweens();
        var rect = new UiRect(new Vector2(10f, 10f), new Vector2(20f, 20f));
        tweens.Step(rect, true, 0.0);
        Assert.True(tweens.Step(rect, true, 1000.0) <= 0.1f / UiConfig.HoverEaseSeconds + 1e-3f);
    }

    [Fact]
    public void ButtonsAreEasedIndependently()
    {
        var tweens = new HoverTweens();
        var a = new UiRect(new Vector2(10f, 10f), new Vector2(20f, 20f));
        var b = new UiRect(new Vector2(60f, 10f), new Vector2(20f, 20f));
        tweens.Step(a, true, 0.0);
        tweens.Step(b, false, 0.0);
        Assert.True(tweens.Step(a, true, 0.05) > 0f);
        Assert.Equal(0f, tweens.Step(b, false, 0.05));
    }
}
