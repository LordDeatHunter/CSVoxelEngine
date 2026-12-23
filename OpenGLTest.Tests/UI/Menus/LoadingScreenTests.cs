using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

public sealed class LoadingScreenTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void ShownProgressEasesMonotonicallyAndNeverPassesTheTarget()
    {
        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c", null);

        var shown = new List<float>();
        var maxTarget = 0f;
        void Feed(float target, int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                view.Update(target, false, Dt);
                maxTarget = MathF.Max(maxTarget, target);
                shown.Add(view.ShownProgress);
                Assert.True(view.ShownProgress <= maxTarget + 1e-6f);
            }
        }

        Feed(0.3f, 30);
        // Eased, not snapped: the first step lands strictly below its target.
        Assert.True(shown[0] < 0.3f);
        Feed(0.6f, 600);
        Assert.InRange(view.ShownProgress, 0.59f, 0.6f);
        Feed(0.2f, 60);

        for (var i = 1; i < shown.Count; i++)
            Assert.True(shown[i] >= shown[i - 1]);
        Assert.False(view.Complete);
    }

    [Fact]
    public void CompletionFillsTheBarThenRevealsTheGame()
    {
        var fresh = new LoadingScreenView();
        Assert.True(fresh.IsFinished);

        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c", "picture.png");
        Assert.False(view.IsFinished);
        Assert.Equal("picture.png", view.BackdropPath);

        view.Update(0.4f, complete: true, 0f);
        Assert.Equal(1f, view.ShownProgress);
        Assert.True(view.Complete);
        Assert.Equal(0f, view.RevealProgress);
        Assert.Equal(1f, view.CardAlpha);
        Assert.False(view.IsFinished);

        var previous = 0f;
        for (var i = 0; i < 600 && !view.IsFinished; i++)
        {
            view.Update(1f, true, Dt);
            Assert.True(view.RevealProgress >= previous);
            previous = view.RevealProgress;
        }
        Assert.True(view.IsFinished);
        Assert.Equal(1f, view.RevealProgress);
        Assert.Equal(0f, view.CardAlpha);

        view.Begin(LoadingScreenKind.Saving, "w", "c", null);
        Assert.False(view.IsFinished);
        Assert.False(view.Complete);
        Assert.False(view.IsRevealing);
        Assert.Equal(0f, view.ShownProgress);
        Assert.Equal(0f, view.RevealProgress);
        Assert.Null(view.BackdropPath);

        // A save has no reveal: it ends at once
        view.Finish();
        Assert.True(view.IsFinished);
        Assert.False(view.IsRevealing);
    }

    /// <summary>The reveal starts only once the load is complete, however long that takes, and then only after the
    /// world's first, slow frames, which the whole picture still covers.</summary>
    [Fact]
    public void TheRevealWaitsForACompleteLoadAndItsCoveredFrames()
    {
        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c", null);

        for (var i = 0; i < 2000; i++)
        {
            view.Update(1f, false, Dt);
            Assert.False(view.IsRevealing);
            Assert.Equal(0f, view.RevealProgress);
            Assert.Equal(1f, view.CardAlpha);
        }

        for (var i = 0; i < HudConfig.LoadingCoveredFrames; i++)
        {
            view.Update(1f, true, 10f);
            Assert.False(view.IsRevealing);
            Assert.Equal(0f, view.RevealProgress);
        }

        view.Update(1f, true, Dt);
        Assert.True(view.IsRevealing);
        Assert.True(view.RevealProgress > 0f);
    }

    /// <summary>A slow frame right after loading moves the reveal no further than a short one may, so it is seen.</summary>
    [Fact]
    public void ASlowFrameNeverSkipsTheReveal()
    {
        var slow = Broken(10f, frames: 1);
        var capped = Broken(LoadingMosaicConfig.MaxStepSeconds, frames: 1);

        Assert.Equal(capped.RevealProgress, slow.RevealProgress);
        Assert.True(slow.RevealProgress < 0.5f);
        Assert.False(slow.IsFinished);
    }

    /// <summary>From the first broken frame to the last tile gone takes under a second at any playable frame rate.</summary>
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(240)]
    public void TheRevealNeverLastsOverASecond(int framesPerSecond)
    {
        var step = 1f / framesPerSecond;
        var view = Broken(step, frames: 0);

        var seconds = 0f;
        while (!view.IsFinished)
        {
            view.Update(1f, true, step);
            seconds += step;
            Assert.True(seconds <= 1f);
        }
    }

    [Fact]
    public void AHeldRevealStaysWhereItWasPut()
    {
        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c", null);
        view.HoldRevealAt(0.4f);

        for (var i = 0; i < 600; i++)
            view.Update(1f, true, Dt);
        Assert.True(view.IsRevealing);
        Assert.Equal(0.4f, view.RevealProgress);
        Assert.False(view.IsFinished);

        view.Finish();
        Assert.True(view.IsFinished);
    }

    // A view whose load completed and whose covered frames passed, then stepped `frames` times by `step` seconds
    private static LoadingScreenView Broken(float step, int frames)
    {
        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c", null);
        for (var i = 0; i < HudConfig.LoadingCoveredFrames; i++)
            view.Update(1f, true, step);
        for (var i = 0; i < frames; i++)
            view.Update(1f, true, step);
        return view;
    }

    [Fact]
    public void SpinnerPhaseIsPeriodicAndBounded()
    {
        var period = HudConfig.LoadingSpinnerPeriodSeconds;
        foreach (var t in new[] { 0.0, 0.37, 1.0, 5.5, 123.456, 10_000.25 })
        {
            var phase = LoadingScreenLayout.SpinnerPhase(t);
            Assert.InRange(phase, 0f, 0.999999f);
            Assert.Equal(phase, LoadingScreenLayout.SpinnerPhase(t + period), 1e-6f);
        }

        var previous = LoadingScreenLayout.SpinnerPhase(0.0);
        for (var i = 1; i < 100; i++)
        {
            var phase = LoadingScreenLayout.SpinnerPhase(period * i / 100.0);
            Assert.True(phase > previous);
            previous = phase;
        }
    }

    [Fact]
    public void TheArcFadesSmoothlyFromItsHeadToNothing()
    {
        var tail = HudConfig.LoadingSpinnerTailTurns;
        Assert.Equal(1f, LoadingScreenLayout.ArcBrightness(0f));
        Assert.Equal(0f, LoadingScreenLayout.ArcBrightness(tail));
        Assert.Equal(0f, LoadingScreenLayout.ArcBrightness(tail + 0.1f));

        // Strictly dimmer the further behind the head, with no jump anywhere along the tail.
        const int samples = 200;
        var previous = 1f;
        for (var i = 1; i <= samples; i++)
        {
            var b = LoadingScreenLayout.ArcBrightness(tail * i / samples);
            Assert.True(b < previous);
            Assert.True(previous - b < 0.05f);
            previous = b;
        }
    }

    [Fact]
    public void SpinnerPointsLieOnTheRingAndWrapEachTurn()
    {
        var screen = new Vector2(1920f, 1080f);
        var center = LoadingScreenLayout.SpinnerCenter(screen);
        foreach (var turns in new[] { -0.3f, 0f, 0.25f, 0.6f })
        {
            var point = LoadingScreenLayout.SpinnerPoint(screen, turns);
            Assert.Equal(LoadingScreenLayout.SpinnerRadius, Vector2.Distance(point, center), 3);
            var wrapped = LoadingScreenLayout.SpinnerPoint(screen, turns + 1f);
            Assert.True(Vector2.Distance(point, wrapped) < 0.01f);
        }
        // The head starts at the top of the ring.
        Assert.True(LoadingScreenLayout.SpinnerPoint(screen, 0f).Y < center.Y);
    }
}
