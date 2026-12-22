using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Networking.Hosting;
using Xunit;

namespace VoxelEngine.Tests.Networking.Hosting;

/// <summary>
/// The hosted world's pacing (<see cref="HostTickPacer"/>): a fast game simulates it at the step rate, a slow one every
/// frame, and the time it is handed always adds up to the time that passed.
/// </summary>
public sealed class HostTickPacerTests
{
    private const double Step = NetworkConfig.HostTickSeconds;
    private const double Slack = NetworkConfig.HostTickSlackSeconds;
    private const double Rounding = 1e-9;

    public static TheoryData<string, double[]> FrameSequences()
    {
        var random = new Random(4711);
        return new TheoryData<string, double[]>
        {
            { "30 fps", Steady(30, 5) },
            { "60 fps", Steady(60, 5) },
            { "75 fps", Steady(75, 5) },
            { "144 fps", Steady(144, 5) },
            { "1000 fps", Steady(1000, 5) },
            { "random", Enumerable.Range(0, 2000).Select(_ => random.NextDouble() * Step * 2.5).ToArray() },
            { "hitch", [.. Steady(200, 1), 0.7, .. Steady(200, 1)] },
        };
    }

    [Theory]
    [MemberData(nameof(FrameSequences))]
    public void TheSimulatedTimeNeverPassesTheRealTimeAndLagsLessThanAStep(string name, double[] frames)
    {
        var pacer = new HostTickPacer();
        double real = 0, simulated = 0;
        foreach (var frame in frames)
        {
            real += frame;
            if (pacer.TryTake(frame, out var elapsed)) simulated += elapsed;
            var lag = real - simulated;
            Assert.True(lag > -Rounding && lag < Step + Rounding, $"{name}: {lag} s behind after {real} s");
        }
    }

    [Theory]
    [InlineData(60)]
    [InlineData(50)]
    [InlineData(30)]
    [InlineData(20)]
    public void AtOrBelowTheStepRateEveryFrameUpdatesWithItsOwnDelta(int fps)
    {
        var frames = Steady(fps, 3);

        Assert.Equal(frames, Updates(new HostTickPacer(), frames));
    }

    [Fact]
    public void FramesJitteringAroundAStepAllUpdate()
    {
        var random = new Random(99);
        var frames = Enumerable.Range(0, 600)
            .Select(_ => Step + (random.NextDouble() * 2 - 1) * Slack * 0.99).ToArray();

        Assert.Equal(frames, Updates(new HostTickPacer(), frames));
    }

    [Theory]
    [InlineData(75)]
    [InlineData(144)]
    [InlineData(200)]
    public void AboveTheStepRateTheUpdatesAverageIt(int fps)
    {
        const double seconds = 10;
        var updates = Updates(new HostTickPacer(), Steady(fps, seconds)).Count;

        Assert.InRange(updates * Step / seconds, 0.97, 1.03);
    }

    [Fact]
    public void ALongFrameOwesAtMostOneExtraStep()
    {
        var pacer = new HostTickPacer();
        Updates(pacer, Steady(200, 1));

        Assert.True(pacer.TryTake(1.0, out _));

        const double after = 0.5;
        var updates = Updates(pacer, Steady(200, after)).Count;
        Assert.InRange(updates, 1, (int)Math.Ceiling(after / Step) + 1);
    }

    private static double[] Steady(int fps, double seconds) =>
        Enumerable.Repeat(1.0 / fps, (int)(fps * seconds)).ToArray();

    // The time each update of these frames was handed
    private static List<double> Updates(HostTickPacer pacer, double[] frames)
    {
        var updates = new List<double>();
        foreach (var frame in frames)
            if (pacer.TryTake(frame, out var elapsed)) updates.Add(elapsed);
        return updates;
    }
}
