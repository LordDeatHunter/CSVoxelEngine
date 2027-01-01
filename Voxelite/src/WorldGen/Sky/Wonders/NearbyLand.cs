using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The islands that can reach a box, collected once, for a growth that asks for the land of many columns in it: the same
/// answer as <see cref="SkyIslandGenerator.CollectSpans"/> without finding the islands again for each. Not thread-safe.
/// </summary>
internal sealed class NearbyLand
{
    private readonly List<SkyIsland> _islands = [];

    internal NearbyLand(int minX, int minZ, int maxX, int maxZ, int minY, int maxY) =>
        SkyIslands.CollectIslands(minX, minZ, maxX, maxZ, _islands, minY, maxY);

    /// <summary>Writes every span of land in column (x, z), its water included, into <paramref name="into"/>
    /// (<see cref="SkyIslandGenerator.MaxSpans"/> long) and returns how many.</summary>
    internal int CollectSpans(int x, int z, Span<(int Bottom, int Top)> into)
    {
        var count = 0;
        foreach (var island in _islands)
        {
            if (island.Plan is { } plan)
            {
                foreach (ref readonly var span in plan.Body.At(x, z)) into[count++] = (span.Bottom, span.Water);
                continue;
            }

            if (SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out _, out var water)) into[count++] = (bottom, water);
        }

        return count;
    }
}
