namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Oases: a rare green pocket deep in the desert — a pond ringed by grass, its own palm and denser
/// flora. Decided per 2^<see cref="WorldFeatureConfig.OasisCellShift"/>-block cell from a pure
/// hash of (cell, seed), gated to the deep desert where <see cref="TerrainGenerator.SurfaceWaterGate"/>
/// keeps ordinary lakes out. The pond carves the heightmap and the water level in
/// <see cref="TerrainGenerator.Compute"/>, the ring's columns are marked in
/// <see cref="ColumnData.Oasis"/> (the chunk fill and the far LOD wear grass there), and the flora
/// generators and the palm species read <see cref="IsDisc"/>. The pond's surface comes from the
/// center's <see cref="TerrainGenerator.LandHeight"/>, so it is one flat level across the disc.
/// </summary>
public static class OasisGenerator
{
    /// <summary>
    /// The oasis a cell holds: its center column (jittered inside the cell) and the pond's surface
    /// (the center's land height less one), or false. A pure function of the cell and the seed.
    /// </summary>
    public static bool TryGetCenter(int cellX, int cellZ, out int centerX, out int centerZ, out int surface)
    {
        surface = 0;
        if (!TryRollCenter(cellX, cellZ, out centerX, out centerZ)) return false;
        var radius = WorldFeatureConfig.OasisRadius;
        if (FeatureExclusion.IntersectsDisc(centerX, centerZ, radius)
            || VoxelEngine.WorldGen.Volcanoes.VolcanoSites.IntersectsConeDisc(centerX, centerZ, radius))
            return false;

        // The deep desert only: where SurfaceWaterGate keeps ordinary lakes out.
        var biome = TerrainGenerator.BiomeWeights(centerX, centerZ, out _, out var desertWeight);
        if (biome != Biome.Desert || TerrainGenerator.SurfaceWaterGate(desertWeight) > 0f) return false;

        surface = (int)TerrainGenerator.LandHeight(centerX, centerZ, out _, out _, out _, out _) - 1;
        return true;
    }

    private static bool TryRollCenter(int cellX, int cellZ, out int centerX, out int centerZ)
    {
        centerX = 0;
        centerZ = 0;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ 0x0A51);
        var roll = (SplitMix64.Mix(h) >> 40) * (1f / (1 << 24));
        if (roll >= WorldFeatureConfig.OasisChance) return false;

        var span = (ulong)(1 << WorldFeatureConfig.OasisCellShift);
        centerX = (cellX << WorldFeatureConfig.OasisCellShift) + (int)(SplitMix64.Mix(h + 1) % span);
        centerZ = (cellZ << WorldFeatureConfig.OasisCellShift) + (int)(SplitMix64.Mix(h + 2) % span);
        return true;
    }

    /// <summary>Reserves space around any successful raw roll without querying land height.</summary>
    internal static bool IntersectsCandidateDisc(int x, int z, int radius)
    {
        var reach = radius + WorldFeatureConfig.OasisRadius;
        var shift = WorldFeatureConfig.OasisCellShift;
        for (var gx = (x - reach) >> shift; gx <= (x + reach) >> shift; gx++)
        for (var gz = (z - reach) >> shift; gz <= (z + reach) >> shift; gz++)
        {
            if (!TryRollCenter(gx, gz, out var cx, out var cz)) continue;
            var dx = (long)cx - x;
            var dz = (long)cz - z;
            if (dx * dx + dz * dz <= (long)reach * reach) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether the column (x, z) is inside an oasis disc, and that oasis's center and surface.
    /// A pure function of (x, z) and the seed.
    /// </summary>
    public static bool TryGetDisc(int x, int z, out int centerX, out int centerZ, out int surface)
    {
        centerX = 0;
        centerZ = 0;
        surface = 0;
        var radius = WorldFeatureConfig.OasisRadius;
        var shift = WorldFeatureConfig.OasisCellShift;
        var minCellX = (x - radius) >> shift;
        var maxCellX = (x + radius) >> shift;
        var minCellZ = (z - radius) >> shift;
        var maxCellZ = (z + radius) >> shift;
        for (var cellX = minCellX; cellX <= maxCellX; cellX++)
        for (var cellZ = minCellZ; cellZ <= maxCellZ; cellZ++)
        {
            if (!TryGetCenter(cellX, cellZ, out var cx, out var cz, out var level)) continue;
            var dx = x - cx;
            var dz = z - cz;
            if (dx * dx + dz * dz > radius * radius) continue;
            centerX = cx;
            centerZ = cz;
            surface = level;
            return true;
        }
        return false;
    }

    /// <summary>Whether the column (x, z) is inside an oasis disc.</summary>
    public static bool IsDisc(int x, int z) => TryGetDisc(x, z, out _, out _, out _);

    /// <summary>Whether the column (x, z) is inside the oasis's pond (the inner disc).</summary>
    public static bool IsPond(int x, int z)
    {
        if (!TryGetDisc(x, z, out var cx, out var cz, out _)) return false;
        var dx = x - cx;
        var dz = z - cz;
        return dx * dx + dz * dz <= WorldFeatureConfig.OasisPondRadius * WorldFeatureConfig.OasisPondRadius;
    }
}
