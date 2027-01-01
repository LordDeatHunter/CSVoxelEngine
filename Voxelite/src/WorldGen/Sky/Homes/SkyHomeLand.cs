using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// The land one site is built on: the open tops of its island or landmass, asked column by column and remembered, and
/// what else hangs about it. One owner, not thread-safe: made for the search of one cell.
/// </summary>
internal sealed class SkyHomeLand(SkyIsland island, List<SkyIsland> around)
{
    private const int NoLand = int.MinValue;
    private readonly Dictionary<(int X, int Z), (int Bottom, int Top, bool Dry)> _landmass = new();

    /// <summary>The island everything stands on.</summary>
    internal SkyIsland Island => island;

    /// <summary>The top of the land in the column, under the island's own open sky: false off it and in its water.</summary>
    internal bool TryTop(int x, int z, out int top)
    {
        if (island.Plan is { } plan)
        {
            var held = plan.Body.TryTop(x, z, out var span);
            top = span.Top;
            return held && span.Water == span.Top;
        }

        (_, top, var dry) = LandmassColumn(x, z);
        return top != NoLand && dry;
    }

    /// <summary>Whether the cell is the island's rock or soil.</summary>
    internal bool IsLand(int x, int y, int z)
    {
        if (island.Plan is { } plan)
        {
            foreach (ref readonly var span in plan.Body.At(x, z))
                if (y >= span.Bottom && y <= span.Top) return true;
            return false;
        }

        var (bottom, top, _) = LandmassColumn(x, z);
        return top != NoLand && y >= bottom && y <= top;
    }

    /// <summary>Whether no other island comes into the inclusive box.</summary>
    internal bool IsClearOfOthers(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        foreach (var other in around)
        {
            if (other == island || Math.Abs(other.CenterX - (minX + maxX) * 0.5f) > other.Radius + (maxX - minX) * 0.5f + 1f
                                || Math.Abs(other.CenterZ - (minZ + maxZ) * 0.5f) > other.Radius + (maxZ - minZ) * 0.5f + 1f)
                continue;
            SkyIslands.Reach(other, out var low, out var high);
            if (low > maxY || high < minY) continue;
            if (Reaches(other, minX, minY, minZ, maxX, maxY, maxZ)) return false;
        }

        return true;
    }

    private static bool Reaches(in SkyIsland other, int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        if (SkyGrowths.Of(other).Meets(minX, minY, minZ, maxX, maxY, maxZ)) return true;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        {
            if (other.Plan is { } plan)
            {
                foreach (ref readonly var span in plan.Body.At(x, z))
                    if (span.Bottom <= maxY && span.Water >= minY) return true;
            }
            else if (SkyIslandGenerator.TryGetColumn(other, x, z, out var bottom, out _, out var water) && bottom <= maxY && water >= minY)
            {
                return true;
            }
        }

        return false;
    }

    private (int Bottom, int Top, bool Dry) LandmassColumn(int x, int z)
    {
        if (_landmass.TryGetValue((x, z), out var column)) return column;
        column = SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top, out var water)
            ? (bottom, top, water == top)
            : (0, NoLand, false);
        _landmass[(x, z)] = column;
        return column;
    }
}
