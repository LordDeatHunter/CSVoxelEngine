using System;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

public class WheelStepsTests
{
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    [InlineData(1.5f)]
    [InlineData(-3f)]
    public void EveryMouseNotchIsOneStep(float notch)
    {
        var wheel = new WheelSteps();
        for (var i = 0; i < 5; i++) Assert.Equal(Math.Sign(notch), wheel.Add(notch));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(3)]
    [InlineData(120)]
    public void ANotchSplitIntoFractionsIsStillOneStep(int parts)
    {
        var wheel = new WheelSteps();
        for (var notch = 0; notch < 5; notch++)
        {
            var steps = 0;
            for (var i = 0; i < parts; i++) steps += wheel.Add(-1f / parts);
            Assert.Equal(-1, steps);
        }
    }

    [Fact]
    public void TurningBackDropsTheUnfinishedNotch()
    {
        var wheel = new WheelSteps();
        Assert.Equal(0, wheel.Add(0.75f));
        Assert.Equal(-1, wheel.Add(-1f));
    }

    [Fact]
    public void ASidewaysScrollNeitherStepsNorLosesTheUnfinishedNotch()
    {
        var wheel = new WheelSteps();
        wheel.Add(0.5f);
        Assert.Equal(0, wheel.Add(0f));
        Assert.Equal(1, wheel.Add(0.5f));
    }
}
