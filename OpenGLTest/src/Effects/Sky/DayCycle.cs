using System;
using System.Numerics;
using VoxelEngine.Rendering;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// GL-free day/night clock: where the sun is at a given lighting time (<see cref="WorldClock.LightingTime"/>)
/// and how much daylight that gives. <see cref="FrameLighting.SetLighting"/> lights the world from
/// it and gameplay that depends on the hour (the slime size roll) reads the same numbers, so the
/// two can never disagree about whether it is night.
/// </summary>
public static class DayCycle
{
    // How far into the cycle the first noon falls, so lighting time 0 is mid-morning (a new world starts earlier)
    private const double NoonShare = 0.1227;

    /// <summary>The first lighting time at which the sun stands highest (its orbit angle a quarter
    /// turn), about 294 s; noon recurs every <see cref="SkyConfig.DayLengthSeconds"/>.</summary>
    public static double NoonTime => NoonShare * SkyConfig.DayLengthSeconds;

    /// <summary>How long the sun is up each cycle, in seconds, half of it either side of noon.</summary>
    public static double DaylightSeconds => SkyConfig.DaylightShare * (double)SkyConfig.DayLengthSeconds;

    /// <summary>The sunrise before lighting time 0 (negative); it recurs every day length.</summary>
    public static double SunriseTime => NoonTime - DaylightSeconds * 0.5;

    /// <summary>The lighting time a newly created world starts at, a bit past dawn. Negative, so it still counts
    /// as day 1; anything measured from a world's start is measured from here.</summary>
    public static double NewWorldTime => SunriseTime + SkyConfig.NewWorldSecondsAfterSunrise;

    /// <summary>The sun's orbit angle at <paramref name="time"/>, in radians, 0 at sunrise: one turn per
    /// <see cref="SkyConfig.DayLengthSeconds"/> about the +Z axis the whole sky turns around, its half above the horizon
    /// taking <see cref="SkyConfig.DaylightShare"/> of the cycle. Wrapped into one turn (in double, before the float cast)
    /// so the angle keeps its precision however long the clock runs.</summary>
    public static float OrbitAngle(double time)
    {
        const double daylight = SkyConfig.DaylightShare;
        var cycles = (time - NoonTime) / SkyConfig.DayLengthSeconds + daylight * 0.5;
        var sinceSunrise = cycles - Math.Floor(cycles);
        var halfTurns = sinceSunrise < daylight
            ? sinceSunrise / daylight
            : 1.0 + (sinceSunrise - daylight) / (1.0 - daylight);
        return (float)(halfTurns * Math.PI);
    }

    /// <summary>The unit direction toward the sun: one orbit per
    /// <see cref="SkyConfig.DayLengthSeconds"/>, at mid-morning at time 0.</summary>
    public static Vector3 SunDirection(double time)
    {
        var angle = OrbitAngle(time);
        return Vector3.Normalize(new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0.35f));
    }

    /// <summary>0 at night to 1 in full day, eased across the horizon from the sun's
    /// <paramref name="elevation"/> (<see cref="SunDirection"/>'s Y).</summary>
    public static float Dayness(float elevation) => MathUtils.SmoothStep((elevation + 0.08f) / 0.33f);

    /// <summary>How deep into the night the lighting clock is: 0 in full day, 1 in full night.</summary>
    public static float NightFactor(double time) => 1f - Dayness(SunDirection(time).Y);
}
