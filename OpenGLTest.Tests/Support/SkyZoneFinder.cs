using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// Finds sky island zones under the current seed for the sky mob tests, so they never pin a coordinate:
/// a zone's center (where its weight is full), or a point of open sky far from every zone.
/// </summary>
internal static class SkyZoneFinder
{
    private const int Step = 160;
    private const int MaxRings = 300;

    /// <summary>The (x, z) center of the nearest zone to the origin, scanning outward, that
    /// <paramref name="accept"/> takes.</summary>
    public static Vector2 Center(Func<SkyZone, bool> accept)
    {
        for (var ring = 0; ring < MaxRings; ring++)
        foreach (var (x, z) in Ring(ring))
        {
            var zone = SkyIslands.ZoneAt(x, z);
            if (!zone.InZone) continue;
            var core = SkyIslands.ZoneAt(zone.CenterX, zone.CenterZ);
            if (core.Weight >= 1f && accept(core)) return new Vector2(core.CenterX, core.CenterZ);
        }
        throw new InvalidOperationException("no sky zone matched");
    }

    // The points of the square ring `ring` steps out from the origin
    private static IEnumerable<(float X, float Z)> Ring(int ring)
    {
        if (ring == 0)
        {
            yield return (0f, 0f);
            yield break;
        }
        for (var i = -ring; i < ring; i++)
        {
            yield return (i * Step, -ring * Step);
            yield return (ring * Step, i * Step);
            yield return (-i * Step, ring * Step);
            yield return (-ring * Step, -i * Step);
        }
    }
}
