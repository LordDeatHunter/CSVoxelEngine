using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

public sealed class SliceComboTests
{
    [Fact]
    public void AFirstPressStartsARightToLeftSwing()
    {
        var combo = new SliceCombo();

        Assert.True(combo.Press());
        Assert.True(combo.Active);
        Assert.False(combo.ReturnSwing);
        Assert.Equal(1, combo.Direction);
    }

    [Fact]
    public void AClickDuringASwingBuffersTheReturnAndAPressAloneDoesNot()
    {
        var combo = new SliceCombo();
        combo.Press();

        Assert.False(combo.Press());     // the button went down: nothing yet
        Assert.False(combo.Click());     // let go: buffered, not started
        Assert.False(combo.ReturnSwing); // still the first swing
        Assert.Equal(1, combo.Direction);

        Assert.True(combo.Advance());    // the first swing ends, the return starts
        Assert.True(combo.Active);
        Assert.True(combo.ReturnSwing);
        Assert.Equal(-1, combo.Direction);
    }

    [Fact]
    public void NoBufferedClickLetsTheComboGoIdle()
    {
        var combo = new SliceCombo();
        combo.Press();

        Assert.False(combo.Advance());
        Assert.False(combo.Active);
        Assert.Equal(0, combo.Direction);
    }

    [Fact]
    public void ChainingAlternatesDirections()
    {
        var combo = new SliceCombo();
        combo.Press();
        combo.Click();       // buffer the return
        combo.Advance();     // start the left-to-right return
        combo.Click();       // buffer another
        combo.Advance();     // start a fresh right-to-left

        Assert.True(combo.Active);
        Assert.False(combo.ReturnSwing);
        Assert.Equal(1, combo.Direction);
    }

    [Fact]
    public void AClickLetGoSoonAfterTheSwingStillAddsTheReturnAndALaterOneStartsFresh()
    {
        var combo = new SliceCombo();
        combo.Press();
        combo.Advance();
        combo.Update(SwordCombo.ChainWindowSeconds * 0.5f);
        Assert.True(combo.Click());
        Assert.True(combo.ReturnSwing);

        combo.Reset();
        combo.Press();
        combo.Advance();
        combo.Update(SwordCombo.ChainWindowSeconds * 1.5f);
        Assert.True(combo.Click());
        Assert.False(combo.ReturnSwing);
    }

    [Fact]
    public void ResetDropsEverything()
    {
        var combo = new SliceCombo();
        combo.Press();
        combo.Click();
        combo.Reset();

        Assert.False(combo.Active);
        Assert.False(combo.ReturnSwing);
        Assert.Equal(0, combo.Direction);
        Assert.False(combo.Advance());
    }
}
