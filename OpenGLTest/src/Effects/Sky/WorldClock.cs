using System;
using Silk.NET.Windowing;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// A world's time: the window clock, or without a window (tests, a dedicated server) the summed frame deltas, and the lighting
/// clock set off from it. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WorldClock(IWindow? window, bool clientMode)
{
    private double _headlessTime;

    // How far the lighting clock still is behind the server's last report (FollowLightingTime)
    private double _behind;

    /// <summary>The window clock, or the headless one: every gameplay time read goes through this.</summary>
    internal double Now => window?.Time ?? _headlessTime;

    /// <summary>
    /// Seconds added to the window clock to get <see cref="LightingTime"/>. Program sets it from
    /// <c>VOXEL_TIME</c> right after construction; a world restored from a save with a lighting
    /// clock overrides it at the Loading -> Playing flip, so the day resumes where it was saved.
    /// </summary>
    public double TimeOffset { get; set; }

    /// <summary>
    /// THE lighting clock: the window (or headless) clock plus <see cref="TimeOffset"/>. Program's
    /// <c>SetLighting</c> and HUD read it, the wind here reads it, and the save stores it as
    /// <see cref="Saves.PlayerSaveData.LightingClock"/>.
    /// </summary>
    public double LightingTime => Now + TimeOffset;

    /// <summary>Sets the lighting clock so <see cref="LightingTime"/> reads <paramref name="time"/>.</summary>
    public void SetLightingTime(double time)
    {
        TimeOffset = time - Now;
        _behind = 0;
    }

    /// <summary>A client's report of the server's day clock. Reports come once a second, each as late as its packet, so a
    /// small error is worked off over the next ones (<see cref="Advance"/>): set outright it would jerk the clouds' shadows,
    /// the waves and the leaves once a second. A large one (the time command, a join) is set.</summary>
    internal void FollowLightingTime(double time)
    {
        _behind = time - LightingTime;
        if (Math.Abs(_behind) > NetworkConfig.NetClockSetSeconds) SetLightingTime(time);
    }

    /// <summary>Holds the lighting clock still for a paused frame: the window clock keeps running, so
    /// the offset gives that time back. A client follows the server's day clock and is left alone.</summary>
    public void HoldLightingClock(double deltaTime)
    {
        if (clientMode)
            return;
        TimeOffset -= deltaTime;
    }

    /// <summary>One frame: the headless clock's step (a window's runs by itself), and a client's nearing of the server's
    /// clock.</summary>
    internal void Advance(double deltaTime)
    {
        if (window == null) _headlessTime += deltaTime;
        if (_behind == 0) return;
        var step = _behind * Math.Min(1.0, deltaTime * NetworkConfig.NetClockFollowRate);
        TimeOffset += step;
        _behind -= step;
    }
}
