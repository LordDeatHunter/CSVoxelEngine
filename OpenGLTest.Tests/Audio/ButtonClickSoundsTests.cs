using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>The two halves of a button click: which edge of the mouse button sounds, and when neither does.</summary>
public sealed class ButtonClickSoundsTests
{
    [Fact]
    public void AClickOnAButtonSoundsOnceGoingDownAndOnceComingUp()
    {
        var clicks = new ButtonClickSounds();

        Assert.Equal(SfxLibrary.UiPressGroup, clicks.Press(onButton: true));
        Assert.Equal(SfxLibrary.UiReleaseGroup, clicks.Release(onButton: true));
    }

    [Fact]
    public void AClickOnNothingIsSilentOnBothEdges()
    {
        var clicks = new ButtonClickSounds();

        Assert.Null(clicks.Press(onButton: false));
        Assert.Null(clicks.Release(onButton: false));
    }

    [Fact]
    public void AButtonThatWentDownComesUpEvenWhenThePointerLeftItOrItsScreenClosed()
    {
        var clicks = new ButtonClickSounds();

        clicks.Press(onButton: true);
        Assert.Equal(SfxLibrary.UiReleaseGroup, clicks.Release(onButton: false));
        // Only that one release: the next, with nothing held, is silent again
        Assert.Null(clicks.Release(onButton: false));
    }

    [Fact]
    public void AReleaseThatLandsOnAButtonSoundsThoughThePressBeganBesideIt()
    {
        var clicks = new ButtonClickSounds();

        Assert.Null(clicks.Press(onButton: false));
        Assert.Equal(SfxLibrary.UiReleaseGroup, clicks.Release(onButton: true));
    }

    [Fact]
    public void APressOnNothingForgetsAButtonHeldBefore()
    {
        var clicks = new ButtonClickSounds();

        // A release the window never delivered (focus lost mid-click) must not leak into the next click
        clicks.Press(onButton: true);
        clicks.Press(onButton: false);
        Assert.Null(clicks.Release(onButton: false));
    }
}
