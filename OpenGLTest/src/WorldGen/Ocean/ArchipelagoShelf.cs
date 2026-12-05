using System;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// The Dynamic archipelago shelf (BIOMEGEN §6): under the hashed island-chain ellipses of
/// <see cref="TerrainIslands.TryGetArchipelago"/> the ocean floor rises to a shallow shelf
/// <see cref="WorldGenerationConfig.ArchipelagoShelfMinDepth"/>..<see cref="WorldGenerationConfig.ArchipelagoShelfMaxDepth"/>
/// blocks under the sea, shallowest where the small-island noise climbs toward an islet, so the water between
/// the islets is light and wadeable. The shelf weight is 1 inside each ellipse up to
/// <see cref="WorldGenerationConfig.ArchipelagoShelfRimInset"/> blocks short of its rim and eases to 0 by
/// <see cref="WorldGenerationConfig.ArchipelagoShelfRimOutset"/> blocks past it (both measured in blocks all around
/// the ellipse, see <see cref="PastRim"/>), so the floor slopes back to the ordinary ocean ramp at the same pitch on
/// a chain's flanks as at its ends. A pure function of (x, z), the seed and the incoming height;
/// it reads no height, so no site factory recurses through it. It only ever lifts a floor that lies below the shelf
/// top and never past it, so island land and every column outside the footprints keep their bits.
/// </summary>
internal static class ArchipelagoShelf
{
    /// <summary>
    /// <paramref name="height"/> lifted toward the shelf top by the shelf weight at (x, z). The input float itself
    /// (bit for bit) at or above the shallowest top, wherever the weight is 0 (outside every footprint's reach and in
    /// the spawn clearing) and at or above the local top.
    /// </summary>
    internal static float Lift(float x, float z, float height)
    {
        // Land and shallow water pay one compare: no top is shallower than the minimum depth
        if (height >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.ArchipelagoShelfMinDepth) return height;
        var weight = Weight(x, z);
        if (weight <= 0f) return height;
        var top = TopAt(x, z);
        // The min keeps a full weight's float rounding from overshooting the top
        return height >= top ? height : MathF.Min(MathUtils.Lerp(height, top, weight), top);
    }

    /// <summary>The shelf top at (x, z): the sea level minus a depth that eases from the maximum between the islets
    /// to the minimum where the small-island noise rises toward one.</summary>
    internal static float TopAt(float x, float z)
    {
        var rise = MathUtils.SmoothStep(WorldGenerationConfig.ArchipelagoShelfDepthNoiseStart,
            WorldGenerationConfig.ArchipelagoShelfDepthNoiseEnd, TerrainNoise.IslandSmallNoise.GetNoise(x, z));
        return WorldGenerationConfig.SeaLevel - MathUtils.Lerp(WorldGenerationConfig.ArchipelagoShelfMaxDepth,
            WorldGenerationConfig.ArchipelagoShelfMinDepth, rise);
    }

    /// <summary>0..1 the shelf weight at (x, z): the strongest footprint over the cells that can reach it, times the
    /// spawn clearing (no island rises there, so no shelf does either).</summary>
    internal static float Weight(float x, float z)
    {
        // Multipliers, not early returns: the flags are compile-time consts
        var enabled = (WorldGenerationConfig.ArchipelagosEnabled ? 1f : 0f)
                      * (WorldGenerationConfig.ArchipelagoShelfEnabled ? 1f : 0f);
        var clear = TerrainRelief.SpawnClear(x, z) * enabled;
        if (clear <= 0f) return 0f;

        var outset = WorldGenerationConfig.ArchipelagoShelfRimOutset;
        var cellBlocks = WorldGenerationConfig.ArchipelagoCellBlocks;
        var reach = WorldGenerationConfig.ArchipelagoMaxHalfLength + outset;
        TerrainSites.CellRange(x, cellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, cellBlocks, reach, out var minZ, out var maxZ);
        var best = 0f;
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TerrainIslands.TryGetFootprint(gx, gz, x, z, outset, out var u, out var v, out var halfLength,
                    out var halfWidth))
                continue;
            var w = 1f - MathUtils.SmoothStep(-WorldGenerationConfig.ArchipelagoShelfRimInset, outset,
                PastRim(u, v, halfLength, halfWidth));
            if (w > best) best = w;
        }

        return best * clear;
    }

    /// <summary>
    /// About how many blocks a point at normalized ellipse coordinates (<paramref name="u"/>, <paramref name="v"/>)
    /// lies past the rim of an ellipse with these half axes, negative inside. The first-order distance to the rim,
    /// (e - 1) / |grad e| with e = sqrt(u² + v²), changes by about one per block all around the ellipse (a plain
    /// distance along the ray from the center would squeeze the band on the flanks of a narrow chain); it is
    /// floored by the distance past the half length, which never exceeds the true distance past the rim, so no
    /// point beyond the footprint cull (half length plus the outset) can still carry weight. At the center it is
    /// at most minus the half width, so it stays continuous wherever the inset band reaches.
    /// </summary>
    internal static float PastRim(float u, float v, float halfLength, float halfWidth)
    {
        var e = MathF.Sqrt(u * u + v * v);
        var ua = u / halfLength;
        var vb = v / halfWidth;
        var g = MathF.Sqrt(ua * ua + vb * vb);
        var firstOrder = g > 0f ? (e - 1f) * e / g : -halfWidth;
        var along = u * halfLength;
        var across = v * halfWidth;
        var radial = MathF.Sqrt(along * along + across * across) - halfLength;
        return MathF.Max(firstOrder, radial);
    }
}
