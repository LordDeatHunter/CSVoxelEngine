using System;

namespace VoxelEngine.Entities.BossMarks;

/// <summary>The two parts of a ground mark's time: the lead, in which it only warns, then the run at its end in which it does
/// its work (none for one that strikes at its end).</summary>
internal static class MarkClock
{
    /// <summary>How far the warning of a mark that lasts <paramref name="total"/> seconds has run, 0..1.</summary>
    public static float Lead01(float total, float left, float run) =>
        total - run <= 0f ? 1f : Math.Clamp((total - left) / (total - run), 0f, 1f);

    /// <summary>How far its work has run, 0..1; 0 while it still warns.</summary>
    public static float Run01(float left, float run) => run <= 0f ? 0f : Math.Clamp(1f - left / run, 0f, 1f);

    /// <summary>Whether its warning is over and it does its work.</summary>
    public static bool IsRunning(float left, float run) => run > 0f && left < run;
}
