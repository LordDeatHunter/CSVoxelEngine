using System;
using System.Collections.Generic;
using System.IO;

namespace VoxelEngine.Saves;

/// <summary>
/// The snapshot a world keeps of its last view (taken when its pause menu opens), which the main menu shows behind
/// its cards (the most recently played world's that exists) and the loading screen behind its own (the world being
/// loaded's). A file in the world's folder beside <c>world.json</c>.
/// </summary>
public static class WorldBackdrop
{
    public const string FileName = "backdrop.png";

    public static string PathFor(WorldInfo world) => Path.Combine(world.Directory, FileName);

    /// <summary>The snapshot of <paramref name="world"/> itself, for its loading and saving screens; null when it has
    /// none yet (a new world) or there is no saved world (a server).</summary>
    public static string? Of(WorldInfo? world, Func<string, bool> exists)
    {
        if (world == null) return null;
        var path = PathFor(world);
        return exists(path) ? path : null;
    }

    /// <summary>The snapshot of the most recently played world that has one (<paramref name="exists"/> says which
    /// files are on disk); null when none has.</summary>
    public static string? Latest(IEnumerable<WorldInfo> worlds, Func<string, bool> exists)
    {
        WorldInfo? best = null;
        foreach (var world in worlds)
        {
            if (best != null && world.LastPlayedUnixMs <= best.LastPlayedUnixMs) continue;
            if (exists(PathFor(world))) best = world;
        }
        return best == null ? null : PathFor(best);
    }
}
