using System;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Rendering.Overlays;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// Pure clock math behind the HUD's held-clock readout (see <see cref="TopStripRenderer.DrawClock"/>):
/// the lighting clock's time of day and day number. The day is the game day
/// (<see cref="SkyConfig.DayLengthSeconds"/> seconds, one sun orbit); its first
/// midnight is half a cycle after <see cref="DayCycle.NoonTime"/>, and day 1 runs from the
/// world's first morning (<see cref="DayCycle.NewWorldTime"/>) to that midnight. No GL calls, so headless tests
/// cover it here instead of through a window.
/// </summary>
public static class Clock
{
    /// <summary>The first lighting time at which the sun stands lowest: midnight, half a cycle
    /// after the first noon.</summary>
    public static double MidnightTime => DayCycle.NoonTime + SkyConfig.DayLengthSeconds * 0.5;

    /// <summary>Seconds into the day, 0 at midnight, wrapping every day length.</summary>
    public static double SecondsSinceMidnight(double time)
    {
        var day = SkyConfig.DayLengthSeconds;
        var shifted = (time - MidnightTime) % day;
        if (shifted < 0.0) shifted += day;
        return shifted;
    }

    /// <summary>Whole days since the world's first morning: day 1 from the world's start to the
    /// first midnight, then one per cycle, rolling over at every midnight.</summary>
    public static int DayNumber(double time) =>
        time < MidnightTime
            ? 1
            : 2 + (int)Math.Floor((time - MidnightTime) / SkyConfig.DayLengthSeconds);

    /// <summary>The 24-hour readout of a lighting time, "HH:MM", over the game day: noon is 12:00 and midnight 00:00,
    /// with sunrise and sunset where <see cref="SkyConfig.DaylightShare"/> puts them.</summary>
    public static string Readout(double time)
    {
        var fraction = SecondsSinceMidnight(time) / SkyConfig.DayLengthSeconds;
        var totalMinutes = (int)(fraction * 24.0 * 60.0 + 1e-9);
        return $"{totalMinutes / 60:D2}:{totalMinutes % 60:D2}";
    }
}
