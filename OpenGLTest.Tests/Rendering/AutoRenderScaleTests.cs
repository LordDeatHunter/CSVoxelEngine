using System;
using VoxelEngine.Rendering;
using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Rendering;

/// <summary>
/// The Auto render scale's rules: over the frame budget it steps down (never under the lowest level), under the raise
/// share it climbs back one step a window (never over 1), in between it holds, it only ever renders at whole steps,
/// and the window right after a change is dropped because its frames still ran at the old size.
/// </summary>
public sealed class AutoRenderScaleTests
{
    private const double Budget = 16.0;
    private static double Step => PostProcessConfig.AutoRenderScaleStep;
    private static int Window => PostProcessConfig.AutoRenderScaleWindow;

    // Feeds one whole decision window of frames at gpuMs; returns whether the last sample changed the scale
    private static bool FeedWindow(AutoRenderScale auto, double gpuMs)
    {
        var changed = false;
        for (var i = 0; i < Window; i++)
            changed = auto.Sample(gpuMs, Budget);
        return changed;
    }

    private static bool OnStep(float scale) => Math.Abs(scale / Step - Math.Round(scale / Step)) < 1e-3;

    [Fact]
    public void OverBudgetStepsDownAtOnceAndNeverUnderTheLowestLevel()
    {
        var auto = new AutoRenderScale();
        Assert.True(FeedWindow(auto, Budget * 1.2));
        Assert.True(auto.Scale < 1f);

        for (var i = 0; i < 100; i++)
            FeedWindow(auto, Budget * 10);
        Assert.Equal(RenderScales.Min, auto.Scale, 1e-4);
    }

    [Fact]
    public void ABiggerOverloadNeverStepsLessFar()
    {
        var last = 1f;
        foreach (var load in new[] { 1.05, 1.3, 1.8, 3.0, 8.0 })
        {
            var next = AutoRenderScale.Next(1f, Budget * load, Budget);
            Assert.True(next <= last);
            Assert.True(next < 1f);
            Assert.True(OnStep(next));
            last = next;
        }
    }

    [Fact]
    public void HeadroomClimbsOneStepAWindowBackToFull()
    {
        var auto = new AutoRenderScale();
        for (var i = 0; i < 100; i++)
            FeedWindow(auto, Budget * 10);

        var light = Budget * PostProcessConfig.AutoRenderScaleRaiseShare * 0.5;
        var previous = auto.Scale;
        for (var i = 0; i < 200 && auto.Scale < 1f; i++)
        {
            FeedWindow(auto, light);
            Assert.True(auto.Scale - previous <= Step + 1e-4);
            Assert.True(auto.Scale >= previous);
            Assert.True(OnStep(auto.Scale));
            previous = auto.Scale;
        }
        Assert.Equal(1f, auto.Scale);
        Assert.False(FeedWindow(auto, light));
    }

    [Fact]
    public void BetweenTheRaiseShareAndTheBudgetItHolds()
    {
        var held = Budget * (PostProcessConfig.AutoRenderScaleRaiseShare + 1.0) / 2.0;
        Assert.Equal(0.7f, AutoRenderScale.Next(0.7f, held, Budget));
        Assert.Equal(1f, AutoRenderScale.Next(1f, held, Budget));
    }

    [Fact]
    public void TheWindowAfterAChangeIsDropped()
    {
        var auto = new AutoRenderScale();
        Assert.True(FeedWindow(auto, Budget * 2));
        var afterFirst = auto.Scale;
        // Still over budget, but those frames may have run at the old size
        Assert.False(FeedWindow(auto, Budget * 2));
        Assert.Equal(afterFirst, auto.Scale);
        Assert.True(FeedWindow(auto, Budget * 2) || auto.Scale == RenderScales.Min);
    }

    [Fact]
    public void ResetReturnsToFullScale()
    {
        var auto = new AutoRenderScale();
        FeedWindow(auto, Budget * 3);
        Assert.True(auto.Scale < 1f);
        auto.Reset();
        Assert.Equal(1f, auto.Scale);
    }

    [Fact]
    public void NoTimeOrNoBudgetIsIgnored()
    {
        var auto = new AutoRenderScale();
        for (var i = 0; i < Window * 4; i++)
        {
            Assert.False(auto.Sample(0, Budget));
            Assert.False(auto.Sample(double.NaN, Budget));
            Assert.False(auto.Sample(Budget * 5, 0));
        }
        Assert.Equal(1f, auto.Scale);
    }

    [Fact]
    public void FullScaleRendersTheWindowsOwnPixels()
    {
        foreach (var length in new[] { 2, 719, 1080, 1920, 2561 })
        {
            Assert.Equal(length, RenderScales.RenderLength(length, 1f));
            Assert.Equal(length, RenderScales.RenderLength(length, RenderScales.FixedScale(RenderScales.Full)!.Value));
            Assert.True(RenderScales.RenderLength(length, RenderScales.Min) <= length);
            Assert.True(RenderScales.RenderLength(length, RenderScales.Min) >= 2);
        }
    }

    [Fact]
    public void LevelsAreAutoThenAscendingFixedScalesEndingAtFull()
    {
        Assert.Null(RenderScales.FixedScale(RenderScales.Auto));
        Assert.Equal(RenderScales.Names.Length - 1, RenderScales.Full);
        var last = 0f;
        for (var level = 1; level <= RenderScales.Full; level++)
        {
            var scale = RenderScales.FixedScale(level)!.Value;
            Assert.True(scale > last);
            Assert.True(scale >= RenderScales.Min);
            last = scale;
        }
        Assert.Equal(1f, last);
    }
}
