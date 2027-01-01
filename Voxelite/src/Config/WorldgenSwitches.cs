using System;

namespace VoxelEngine.Config;

/// <summary>
/// The worldgen feature flags' switchboard: every <c>*Enabled</c> flag of the worldgen config classes is on unless
/// <c>VOXEL_WORLDGEN_OFF</c> names it (<c>VOXEL_WORLDGEN_OFF=trees,noisecaves,towers</c>, the flag's name without
/// "Enabled", any case), so a perf run can generate the real world minus one feature without a rebuild. Read once, when
/// a config class is first touched, into <c>static readonly</c> fields the JIT folds like constants. A measuring tool only:
/// the world it generates is another world, so never open a save with it.
/// </summary>
internal static class WorldgenSwitches
{
    private static readonly string[] Off = Parse(Environment.GetEnvironmentVariable("VOXEL_WORLDGEN_OFF"));

    /// <summary>Whether the feature <paramref name="name"/> generates; one that is switched off says so in the log, so a
    /// misspelled name shows by its missing line.</summary>
    internal static bool IsOn(string name)
    {
        if (!IsListed(Off, name)) return true;
        Log.WriteLine($"Worldgen: {name} is off (VOXEL_WORLDGEN_OFF)");
        return false;
    }

    /// <summary><see cref="IsOn"/> as the 0..1 share the terrain terms multiply by.</summary>
    internal static float Share(string name) => IsOn(name) ? 1f : 0f;

    internal static string[] Parse(string? value) =>
        value?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    internal static bool IsListed(string[] off, string name) => Array.Exists(off, o => o.Equals(name, StringComparison.OrdinalIgnoreCase));
}
