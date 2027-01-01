using System;
using System.Globalization;

namespace VoxelEngine.Core;

/// <summary>
/// The in-process A/B switch: with <c>VOXEL_ARMS</c> set, frames rotate through its arms in blocks of
/// <see cref="BlockFrames"/>, so every arm shares the scene, the clocks and whatever else the machine is doing, which
/// two separate runs never do. The value is either a count (<c>VOXEL_ARMS=2</c>: prototype code branches on
/// <see cref="Current"/>, tagged <c>// TEMP-DIAG</c> and stripped before a commit) or a <c>;</c>-separated list of
/// <c>VOXEL_GRAPHICS</c> values (<c>VOXEL_ARMS=high;high,shadows=off</c>: each arm applies its graphics options, no
/// code needed). <see cref="FrameLog"/> records each frame's arm and <c>tools/perf-bench.py</c> compares them.
/// Main thread only.
/// </summary>
public static class FrameArms
{
    /// <summary>Frames one arm runs before the next takes over: long enough that the frames still in flight across a
    /// switch, which the report drops, are the minority.</summary>
    public const int BlockFrames = 40;

    private static long _frame;

    /// <summary>The graphics spec of each arm, or empty entries when only a count was given.</summary>
    public static readonly string[] Specs = Parse(Environment.GetEnvironmentVariable("VOXEL_ARMS"));

    /// <summary>True when there are arms to rotate through.</summary>
    public static readonly bool Enabled = Specs.Length > 1;

    /// <summary>The arm this frame runs, 0 when off.</summary>
    public static int Current { get; private set; }

    /// <summary>Moves on to the next frame; <see cref="FrameProfiler.EndFrame"/> calls it once per frame.</summary>
    internal static void Advance()
    {
        if (Enabled) Current = ArmOf(++_frame, Specs.Length);
    }

    internal static int ArmOf(long frame, int arms) => (int)(frame / BlockFrames % arms);

    internal static string[] Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        if (int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            var unnamed = new string[Math.Clamp(count, 0, 16)];
            Array.Fill(unnamed, string.Empty);
            return unnamed;
        }

        return value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
