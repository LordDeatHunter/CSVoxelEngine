using System;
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

    private static double[] Steady(int fps, double seconds) =>
        Enumerable.Repeat(1.0 / fps, (int)(fps * seconds)).ToArray();
}
