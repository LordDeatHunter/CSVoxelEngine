using System;
using VoxelEngine.Effects.Sky;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// Which frame of its sheet a clock item shows: <see cref="HandFrames"/> dials with an hour and a minute hand, then
/// <see cref="DiscFrames"/> turns of a sun and moon disc under a fixed pointer. The player picks one of the two faces
/// (<see cref="GameSettings.ClockShowsDisc"/>). No GL calls; the sheet comes from tools/generate-dial-sprites.py.
/// </summary>
public static class ClockFace
{
    /// <summary>Frames of the hands: a quarter hour each over the dial's twelve hours, 12:00 first.</summary>
    public const int HandFrames = 48;

    /// <summary>Frames of the disc: even turns clockwise, the sun at the pointer first.</summary>
    public const int DiscFrames = 24;

    /// <summary>The lighting time every drawn clock shows, set once a frame with the frame's lighting. Main thread only.</summary>
    public static double Time { get; set; }

    /// <summary>The frame of the hands at a lighting time: the last quarter hour <see cref="Clock.Readout"/> passed.</summary>
    public static int HandFrame(double time)
    {
        var quarters = Clock.SecondsSinceMidnight(time) / SkyConfig.DayLengthSeconds * HandFrames * 2.0;
        return (int)(quarters + 1e-9) % HandFrames;
    }

    /// <summary>The frame of the disc at a lighting time. It turns with the sun itself (<see cref="DayCycle.OrbitAngle"/>),
    /// so its horizon passes the pointer at sunrise and sunset however long the day is.</summary>
    public static int DiscFrame(double time)
    {
        var pastNoon = DayCycle.OrbitAngle(time) / MathF.Tau - 0.25f;
        return HandFrames + MathUtils.Mod(MathUtils.FloorToInt(pastNoon * DiscFrames + 0.5f), DiscFrames);
    }

    /// <summary>The frame of the face the player picked, at <see cref="Time"/>.</summary>
    public static int CurrentFrame() => GameSettings.ClockShowsDisc ? DiscFrame(Time) : HandFrame(Time);
}
