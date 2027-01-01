using System;
using System.Numerics;

namespace VoxelEngine.Effects.Tower;

/// <summary>
/// How hard a defeated tower trembles by the clock of its end (<see cref="Simulation.Tower.TowerRecord.DomeSeconds"/>): it
/// sets in while the forcefield still goes, grows past the end of the scene and is hardest when the collapse begins.
/// GL-free.
/// </summary>
public static class TowerTremor
{
    // The two axes shudder at rates that never fall into step, in radians a second
    private static readonly Vector2 Fast = new(61f, 53f);
    private static readonly Vector2 Slow = new(23f, 29f);

    /// <summary>0 (still) to 1; still again once the collapse has taken over.</summary>
    public static float Strength(float seconds)
    {
        if (seconds <= TowerSceneConfig.TremorFromSeconds || seconds >= TowerSceneConfig.EndSeconds) return 0f;
        var since = seconds - TowerSceneConfig.TremorFromSeconds;
        var grown = since / (TowerSceneConfig.EndSeconds - TowerSceneConfig.TremorFromSeconds);
        return MathUtils.SmoothStep(MathUtils.Clamp01(since / TowerSceneConfig.TremorRiseSeconds))
               * MathUtils.Lerp(TowerSceneConfig.TremorStartStrength, 1f, grown);
    }

    /// <summary>Where the top of the tower is swayed to, along x and z in blocks.</summary>
    public static Vector2 Sway(float seconds)
    {
        var reach = TowerSceneConfig.TremorSwayBlocks * Strength(seconds);
        return new Vector2(Shudder(Fast.X, Slow.X, seconds), Shudder(Fast.Y, Slow.Y, seconds)) * reach;
    }

    // -1..1
    private static float Shudder(float fast, float slow, float seconds) =>
        0.6f * MathF.Sin(fast * seconds) + 0.4f * MathF.Sin(slow * seconds);
}
