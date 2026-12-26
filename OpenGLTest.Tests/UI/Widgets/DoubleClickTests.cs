using System.Numerics;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

/// <summary>A double click (<see cref="DoubleClick"/>) is two clicks close in time and place, with nothing between.</summary>
public sealed class DoubleClickTests
{
    private const double Soon = WaypointConfig.DoubleClickSeconds * 0.5;
    private const double Late = WaypointConfig.DoubleClickSeconds * 2.0;
    private static readonly Vector2 Here = new(400f, 300f);
    private static readonly Vector2 Beside = Here + new Vector2(WaypointConfig.DoubleClickDistance * 0.5f, 0f);
    private static readonly Vector2 Away = Here + new Vector2(WaypointConfig.DoubleClickDistance * 3f, 0f);

    [Fact]
    public void TwoQuickClicksOnOneSpotAreOneAndAThirdStartsOver()
    {
        var clicks = new DoubleClick();
        Assert.False(clicks.Click(Here, 10.0));
        Assert.True(clicks.Click(Beside, 10.0 + Soon));
        Assert.False(clicks.Click(Beside, 10.0 + Soon * 1.5));
    }

    [Fact]
    public void ASlowOrDistantSecondClickIsAFirstOne()
    {
        var clicks = new DoubleClick();
        Assert.False(clicks.Click(Here, 10.0));
        Assert.False(clicks.Click(Here, 10.0 + Late));
        Assert.False(clicks.Click(Away, 10.0 + Late + Soon));
        Assert.True(clicks.Click(Away, 10.0 + Late + Soon * 1.5));
    }

    [Fact]
    public void ADragBetweenTwoClicksBreaksThem()
    {
        var clicks = new DoubleClick();
        Assert.False(clicks.Click(Here, 10.0));
        clicks.Reset();
        Assert.False(clicks.Click(Here, 10.0 + Soon));
    }
}
