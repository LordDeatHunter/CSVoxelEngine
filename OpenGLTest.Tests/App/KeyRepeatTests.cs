using Silk.NET.Input;
using VoxelEngine.App;
using Xunit;

namespace VoxelEngine.Tests.App;

/// <summary>A held editing key waits, then presses itself again and again until it is let go or another key takes over.</summary>
public sealed class KeyRepeatTests
{
    private const double Delay = UiConfig.KeyRepeatDelaySeconds;
    private const double Interval = UiConfig.KeyRepeatIntervalSeconds;

    [Fact]
    public void AHeldKeyRepeatsAfterTheDelayUntilItIsLetGo()
    {
        var repeat = new KeyRepeat();
        repeat.Press(Key.V);
        Assert.Null(repeat.Step(Delay * 0.9, _ => true));
        Assert.Equal(Key.V, repeat.Step(Delay * 0.2, _ => true));
        Assert.Equal(Key.V, repeat.Step(Interval * 1.1, _ => true));

        Assert.Null(repeat.Step(Interval, _ => false));
        Assert.Null(repeat.Step(Delay * 2, _ => true));
    }

    [Fact]
    public void ANewPressStartsTheDelayOverAndAKeyThatDoesNotRepeatEndsIt()
    {
        var repeat = new KeyRepeat();
        repeat.Press(Key.V);
        Assert.Equal(Key.V, repeat.Step(Delay * 1.1, _ => true));
        repeat.Press(Key.Backspace);
        Assert.Null(repeat.Step(Delay * 0.9, _ => true));
        Assert.Equal(Key.Backspace, repeat.Step(Delay * 0.2, _ => true));

        repeat.Press(null);
        Assert.Null(repeat.Step(Delay * 2, _ => true));
    }
}
