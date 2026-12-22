using System;

namespace VoxelEngine.Networking.Hosting;

/// <summary>
/// Decides which frames of a hosting game also update the hosted world, so it simulates about once per
/// <see cref="NetworkConfig.HostTickSeconds"/> however fast the game draws; a frame of a full step or longer always
/// updates. The time not yet simulated and the credit toward the next step are kept apart: an update is handed all of
/// the former, so no time is lost or doubled, while only the latter carries a remainder over (75 fps still averages
/// the full rate) and is capped at one step, so a long frame never starts a burst. Main thread only.
/// </summary>
internal sealed class HostTickPacer
{
    private double _pending;
    private double _credit;

    /// <summary>Counts one frame; true when the world is due an update, with the time since its last one in
    /// <paramref name="elapsed"/>.</summary>
    internal bool TryTake(double frameSeconds, out double elapsed)
    {
        _pending += frameSeconds;
        _credit += frameSeconds;
        if (_credit < NetworkConfig.HostTickSeconds
            && frameSeconds < NetworkConfig.HostTickSeconds - NetworkConfig.HostTickSlackSeconds)
        {
            elapsed = 0;
            return false;
        }

        elapsed = _pending;
        _pending = 0;
        _credit = Math.Clamp(_credit - NetworkConfig.HostTickSeconds, 0, NetworkConfig.HostTickSeconds);
        return true;
    }
}
