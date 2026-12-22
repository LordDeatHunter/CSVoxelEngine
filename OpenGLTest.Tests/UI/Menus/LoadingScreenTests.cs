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
        view.Begin(LoadingScreenKind.Loading, "w", "c");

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
    public void CompletionSnapsToFullThenFadesOut()
    {
        var fresh = new LoadingScreenView();
        Assert.True(fresh.IsFinished);

        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c");
        Assert.False(view.IsFinished);

        view.Update(0.4f, complete: true, 0f);
        Assert.Equal(1f, view.ShownProgress);
        Assert.True(view.Complete);
        Assert.Equal(1f, view.FadeAlpha);
        Assert.False(view.IsFinished);

        var elapsed = 0f;
        var previousAlpha = view.FadeAlpha;
        while (elapsed < HudConfig.LoadingFadeSeconds * 2f)
        {
            view.Update(1f, true, Dt);
            elapsed += Dt;
            Assert.True(view.FadeAlpha <= previousAlpha);
            previousAlpha = view.FadeAlpha;
            if (elapsed < HudConfig.LoadingFadeSeconds - Dt)
                Assert.False(view.IsFinished);
        }
        Assert.Equal(0f, view.FadeAlpha, 1e-5f);
        Assert.True(view.IsFinished);

        view.Begin(LoadingScreenKind.Saving, "w", "c");
        Assert.False(view.IsFinished);
        Assert.False(view.Complete);
        Assert.Equal(0f, view.ShownProgress);
        Assert.Equal(1f, view.FadeAlpha);

        view.Finish();
        Assert.True(view.IsFinished);
    }

    /// <summary>The world's first frames are slow (first use of every pass): the cover stays up through them, and a
    /// slow frame after them moves the fade no further than a short one may.</summary>
    [Fact]
    public void SlowFirstFramesNeverShowThroughNorSwallowTheFade()
    {
        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c");

        for (var i = 0; i < HudConfig.LoadingCoveredFrames; i++)
        {
            view.Update(1f, true, HudConfig.LoadingFadeSeconds * 2f);
            Assert.Equal(1f, view.FadeAlpha);
        }

        view.Update(1f, true, HudConfig.LoadingFadeSeconds * 2f);
        Assert.InRange(view.FadeAlpha, 0.5f, 0.999f);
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
