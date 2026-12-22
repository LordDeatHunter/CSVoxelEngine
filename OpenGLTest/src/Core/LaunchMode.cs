using System;
using System.Globalization;
using VoxelEngine.Player;

namespace VoxelEngine.Core;

/// <summary>
/// Decides whether a launch goes to the main menu or straight into a storeless world.
/// <see cref="Camera"/> reads VOXEL_SPAWN and VOXEL_LOOK on every construction, and a store-backed
/// world marks its spawn settled from a VOXEL_SPAWN eye, so a dev override must never reach a
/// persisted world: any of the three dev variables skips the menu and builds the storeless world
/// exactly as before (no persistence, byte-identical scripted runs), on the default seed unless VOXEL_SEED names one. VOXEL_TIME
/// alone does not bypass, because the per-world lighting-clock rebase carries it into a menu world.
/// Camera keeps its own private copies of the variable names on purpose: touching it would risk
/// the byte-identical scripted path.
/// </summary>
public static class LaunchMode
{
    public const string ScriptVariable = "VOXEL_SCRIPT";
    public const string SpawnVariable = "VOXEL_SPAWN";
    public const string LookVariable = "VOXEL_LOOK";
    public const string SeedVariable = "VOXEL_SEED";

    /// <summary>
    /// True when any dev override is set to something other than whitespace, the same rule
    /// Program and Camera apply when they read those variables.
    /// </summary>
    public static bool BypassesMenu(Func<string, string?> env) =>
        !string.IsNullOrWhiteSpace(env(ScriptVariable))
        || !string.IsNullOrWhiteSpace(env(SpawnVariable))
        || !string.IsNullOrWhiteSpace(env(LookVariable));

    /// <summary>The seed of the storeless world: VOXEL_SEED's whole number, else the default one. It alone does not
    /// bypass the menu, and a saved world never reads it.</summary>
    public static int Seed(Func<string, string?> env)
    {
        var text = env(SeedVariable);
        if (string.IsNullOrWhiteSpace(text)) return WorldSeed.Default;
        if (int.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture, out var seed))
            return seed;
        Log.WriteLine($"Ignoring {SeedVariable}=\"{text}\": expected a whole number");
        return WorldSeed.Default;
    }
}
