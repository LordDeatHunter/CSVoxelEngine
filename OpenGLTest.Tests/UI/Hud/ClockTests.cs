using System;
using VoxelEngine.Effects.Sky;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.UI.Hud;

/// <summary>
/// The held clock's rules (<see cref="Clock"/>): the day rolls over at midnight, the readout runs
/// 00:00..23:59 over one game day, and both follow the lighting clock the sun moves on.
/// </summary>
public sealed class ClockTests
{
    private const double Day = SkyConfig.DayLengthSeconds;

    [Fact]
    public void TheDayRollsOverAtMidnight()
    {
        // The first morning is day 1, the first midnight starts day 2, and each cycle adds one
        Assert.Equal(1, Clock.DayNumber(0.0));
        Assert.Equal(1, Clock.DayNumber(Clock.MidnightTime - 1.0));
        Assert.Equal(2, Clock.DayNumber(Clock.MidnightTime));
        Assert.Equal(2, Clock.DayNumber(Clock.MidnightTime + Day - 1.0));
        Assert.Equal(3, Clock.DayNumber(Clock.MidnightTime + Day));
    }

    [Fact]
    public void MidnightIsWhenTheSunStandsLowest()
    {
        var elevation = DayCycle.SunDirection(Clock.MidnightTime).Y;
        for (var t = 0.0; t < Day * 2.0; t += 7.0)
            Assert.True(DayCycle.SunDirection(t).Y >= elevation - 1e-4,
                $"the sun stands lower than midnight's at {t}: {DayCycle.SunDirection(t).Y}");

        // Noon is the other extreme, half a cycle from midnight
        Assert.True(DayCycle.SunDirection(Clock.MidnightTime + Day * 0.5).Y > 0.9f);
    }

    [Fact]
    public void TheSunIsUpForTheDaylightShareAndMovesWithoutAJump()
    {
        var up = 0;
        var last = DayCycle.SunDirection(-1.0);
        for (var t = 0; t < (int)Day; t++)
        {
            var sun = DayCycle.SunDirection(t);
            if (sun.Y > 0f) up++;
            Assert.True(System.Numerics.Vector3.Distance(sun, last) < 0.01f, $"the sun jumped at {t}");
            last = sun;
        }
        Assert.InRange(up, Day * SkyConfig.DaylightShare - 2.0, Day * SkyConfig.DaylightShare + 2.0);
        Assert.InRange(DayCycle.SunDirection(DayCycle.NoonTime - DayCycle.DaylightSeconds * 0.5).Y, -0.01f, 0.01f);
        Assert.InRange(DayCycle.SunDirection(DayCycle.NoonTime + DayCycle.DaylightSeconds * 0.5).Y, -0.01f, 0.01f);
    }

    [Fact]
    public void TheHandsPointAtTheReadoutTwiceADay()
    {
        for (var t = 1.0; t < Day; t += 13.0)
        {
            var parts = Clock.Readout(t).Split(':');
            var quarters = int.Parse(parts[0]) % 12 * 4 + int.Parse(parts[1]) / 15;
            Assert.Equal(quarters, ClockFace.HandFrame(t));
            Assert.Equal(ClockFace.HandFrame(t), ClockFace.HandFrame(t + Day * 0.5));
        }
    }

    [Fact]
    public void TheDiscHasTheSunAtThePointerWhileItIsUp()
    {
        Assert.Equal(ClockFace.HandFrames, ClockFace.DiscFrame(DayCycle.NoonTime));
        for (var t = 0.0; t < Day; t += 13.0)
        {
            var frame = ClockFace.DiscFrame(t);
            Assert.InRange(frame, ClockFace.HandFrames, ClockFace.HandFrames + ClockFace.DiscFrames - 1);
            // How high the drawn sun stands agrees with the real one, up to the half frame it is rounded by
            var turn = (frame - ClockFace.HandFrames) * Math.Tau / ClockFace.DiscFrames;
            Assert.Equal(Math.Sin(DayCycle.OrbitAngle(t)), Math.Cos(turn), Math.PI / ClockFace.DiscFrames + 0.001);
        }
    }

    [Fact]
    public void TheReadoutRunsTheWholeDay()
    {
        Assert.Equal("00:00", Clock.Readout(Clock.MidnightTime));
        Assert.Equal("12:00", Clock.Readout(Clock.MidnightTime + Day * 0.5));
        Assert.Equal("23:59", Clock.Readout(Clock.MidnightTime + Day * (1439.5 / 1440.0)));

        // It wraps rather than running past 23:59, and is continuous across the rollover
        Assert.Equal("00:00", Clock.Readout(Clock.MidnightTime + Day));
        for (var t = 0.0; t < Day * 2.0; t += 13.0)
        {
            var readout = Clock.Readout(t);
            Assert.Matches(@"^([01]\d|2[0-3]):[0-5]\d$", readout);
        }
    }
}
