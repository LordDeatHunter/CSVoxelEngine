using System;

namespace VoxelEngine.Electricity;

/// <summary>Turns a share into one of a few levels that hold still: the level changes only once the share is
/// <see cref="ElectricConfig.LevelSlack"/> past the edge between two, so a supply near an edge never makes a lamp flicker
/// or a chunk mesh over and over. GL-free.</summary>
public static class LevelGauge
{
    /// <summary>The level (0..<paramref name="edges"/>.Length) for <paramref name="share"/>, coming from
    /// <paramref name="level"/>. Nothing at all is always level 0, and everything always the highest.</summary>
    public static int Next(int level, float share, ReadOnlySpan<float> edges)
    {
        if (share <= 0f) return 0;
        if (share >= 1f) return edges.Length;
        level = Math.Clamp(level, 0, edges.Length);
        while (level < edges.Length && share >= edges[level] + ElectricConfig.LevelSlack) level++;
        while (level > 0 && share < edges[level - 1] - ElectricConfig.LevelSlack) level--;
        return level;
    }
}
