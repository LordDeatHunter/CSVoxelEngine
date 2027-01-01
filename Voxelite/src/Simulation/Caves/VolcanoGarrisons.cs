using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// When a volcano dungeon's halls are garrisoned: a hall is armed until a target rouses it
/// (<see cref="VolcanoShaftSpawns.TryRousedHall"/>), then its whole garrison is raised at once, each guard at its post,
/// and the hall stays quiet for <see cref="MobConfig.VolcanoGarrisonQuietSeconds"/> whether the guards die, wander off
/// or are left alone, so a cleared hall is not refilled behind the player's back. A hall that still holds guards (a
/// loaded save's) is not raised again either. The quiet clocks live in memory only: a reloaded world starts armed.
/// Authoritative side only; a client sees the guards as mirrored mobs. Main thread only.
/// </summary>
internal sealed class VolcanoGarrisons
{
    private readonly Dictionary<(int AxisX, int AxisZ, int Floor), float> _quietUntil = new();
    private float _clock;

    /// <summary>Whether a hall is still quiet from its last raising.</summary>
    internal bool IsQuiet(VolcanoSite site, int floor) =>
        _quietUntil.TryGetValue((site.Deep.AxisX, site.Deep.AxisZ, floor), out var until) && _clock < until;

    /// <summary>
    /// Advances the quiet clocks and raises the garrison of every armed hall a target rouses. <paramref name="guarded"/>
    /// tells whether a hall still holds a guard; <paramref name="raise"/> stands one guard on a post's floor cell
    /// (kind and tier from <see cref="VolcanoShaftSpawns"/>) and returns false while it cannot (the post's chunk is not
    /// loaded yet, the hard cap is full), which leaves the hall armed for the next call.
    /// </summary>
    internal void Update(float deltaTime, IReadOnlyList<IMobTarget> targets, Func<VolcanoSite, int, bool> guarded,
        Func<int, int, int, string, int, bool> raise)
    {
        _clock += deltaTime;
        for (var t = 0; t < targets.Count; t++)
        {
            var feet = targets[t].Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            if (!VolcanoShaftSpawns.TryRousedHall(feet, out var site, out var floor) || IsQuiet(site, floor)) continue;
            if (!guarded(site, floor) && !Raise(site, floor, raise)) continue;
            _quietUntil[(site.Deep.AxisX, site.Deep.AxisZ, floor)] = _clock + MobConfig.VolcanoGarrisonQuietSeconds;
        }
    }

    // Stands every guard of the hall; false when none could be raised
    private static bool Raise(VolcanoSite site, int floor, Func<int, int, int, string, int, bool> raise)
    {
        var raised = false;
        var tier = VolcanoShaftSpawns.TierOf(floor);
        foreach (var (x, groundY, z, caster) in VolcanoShaftSpawns.Posts(site, floor))
            raised |= raise(x, groundY, z, VolcanoShaftSpawns.KindFor(caster), tier);
        return raised;
    }
}
