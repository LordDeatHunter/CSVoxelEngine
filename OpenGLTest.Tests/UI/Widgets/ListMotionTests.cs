using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

/// <summary>The eased list scroll and the pick highlight's cross-fade.</summary>
public class ListMotionTests
{
    [Fact]
    public void AnEasedScrollGlidesMonotonicallyOntoItsTargetWithoutOvershooting()
    {
        var scroll = new SmoothScroll();
        scroll.Step(0f);
        scroll.EaseTo(300f);
        var last = scroll.Shown;
        for (var frame = 1; frame <= 120; frame++)
        {
            scroll.Step(frame / 60f);
            Assert.True(scroll.Shown >= last && scroll.Shown <= 300f);
            last = scroll.Shown;
        }
        Assert.Equal(300f, scroll.Shown);
    }

    [Fact]
    public void QuickWheelNotchesAddUpOnTheTargetWhileAJumpLandsAtOnce()
    {
        var scroll = new SmoothScroll();
        scroll.Step(0f);
        scroll.EaseTo(scroll.Target + 100f);
        scroll.Step(1f / 60f);
        scroll.EaseTo(scroll.Target + 100f);
        Assert.Equal(200f, scroll.Target);
        Assert.True(scroll.Shown < scroll.Target);

        scroll.JumpTo(50f);
        Assert.Equal(50f, scroll.Shown);
        Assert.Equal(50f, scroll.Target);
    }

    [Fact]
    public void ANewPickFadesInWhileTheLastOneFadesOut()
    {
        var fade = new SelectionFade();
        var first = SelectionFade.KeyOf(5, 0);
        var second = SelectionFade.KeyOf(0, 42);
        fade.Step(first, 0f);
        fade.Step(first, 10f);
        Assert.Equal(1f, fade.Amount(first, 10f));

        fade.Step(second, 20f);
        Assert.Equal(1f, fade.Amount(first, 20f));
        Assert.Equal(0f, fade.Amount(second, 20f));
        var mid = 20f + UiConfig.SelectionFadeSeconds * 0.5f;
        Assert.InRange(fade.Amount(second, mid), 0.01f, 0.99f);
        Assert.InRange(fade.Amount(first, mid), 0.01f, 0.99f);
        var done = 20f + UiConfig.SelectionFadeSeconds;
        Assert.Equal(1f, fade.Amount(second, done));
        Assert.Equal(0f, fade.Amount(first, done));
        Assert.Equal(0f, fade.Amount(SelectionFade.KeyOf(9, 0), done));
    }

    [Fact]
    public void NoPickNeverHighlightsAndStacksNeverShareAKeyWithInstances()
    {
        Assert.Equal(0, SelectionFade.KeyOf(0, 0));
        Assert.NotEqual(SelectionFade.KeyOf(7, 0), SelectionFade.KeyOf(0, 7));
        var fade = new SelectionFade();
        fade.Step(0, 0f);
        Assert.Equal(0f, fade.Amount(0, 5f));
    }
}
