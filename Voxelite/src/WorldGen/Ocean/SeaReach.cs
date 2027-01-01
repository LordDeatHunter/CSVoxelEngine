namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// Whether a hashed feature's footprint meets the sea: the verdict a feature that levels or digs ground below the sea
/// level and keeps it dry (an oasis basin, a meteor crater) asks before it stands, so it never leaves dry ground under
/// the sea level beside the sea's water. A pure function of position and seed.
/// </summary>
internal static class SeaReach
{
    /// <summary>
    /// Whether the column (x, z) is sea: classified <see cref="Biome.Ocean"/>, the columns whose water stands at the
    /// sea level (<see cref="WaterBodies.WaterLevelFor"/>). Reads only the folded ocean weight, the first thing
    /// <see cref="BiomeClassifier.Classify"/> decides, so no climate is sampled.
    /// </summary>
    internal static bool IsSea(float x, float z) =>
        WorldGenerationConfig.BiomesEnabled
        && BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _) >= WorldGenerationConfig.OceanShoreWeight;

    /// <summary>
    /// Whether any column of the disc of <paramref name="radius"/> round (x, z) is sea. Every column is read, so a
    /// feature refused by it has no sea column inside the disc; pass the footprint's radius plus one so the columns
    /// beside its edge are counted too. Costs about pi r^2 ocean-weight reads: cache the verdict.
    /// </summary>
    internal static bool Meets(int x, int z, int radius)
    {
        var r2 = radius * radius;
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            if (dx * dx + dz * dz > r2) continue;
            if (IsSea(x + dx, z + dz)) return true;
        }
        return false;
    }
}
