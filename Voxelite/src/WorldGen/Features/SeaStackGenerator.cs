using System;
using VoxelEngine.WorldGen.Ocean;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Sea stacks: rock pillars rising out of the shallow ocean near a coast, decided per
/// 2^<see cref="WorldFeatureConfig.SeaStackCellShift"/>-block cell from a pure hash of
/// (cell, seed). A site raises every column of its disc to a tapered top above the waterline, so
/// the raise is part of the heightmap itself (<see cref="TerrainGenerator.Compute"/>): the far LOD
/// reads the same heights, the columns become land (stone above the beach band, sand at the
/// skirt), and the ravine cut still applies to the pillar like to any other rock.
/// </summary>
public static class SeaStackGenerator
{
    /// <summary>
    /// The stack top for column (x, z) whose land height is <paramref name="height"/> in
    /// <paramref name="biome"/>: the highest site disc reaching it, tapered down from the center,
    /// or <paramref name="height"/> itself when no shallow-ocean site does. A pure function.
    /// </summary>
    public static int TopAt(int x, int z, int height, Biome biome)
    {
        if (biome != Biome.Ocean) return height;
        if (height > WorldGenerationConfig.SeaLevel - 1
            || height < WorldGenerationConfig.SeaLevel - WorldFeatureConfig.SeaStackShallowDepth)
            return height;

        var radius = WorldFeatureConfig.SeaStackRadius;
        var shift = WorldFeatureConfig.SeaStackCellShift;
        var minCellX = (x - radius) >> shift;
        var maxCellX = (x + radius) >> shift;
        var minCellZ = (z - radius) >> shift;
        var maxCellZ = (z + radius) >> shift;
        var best = height;
        var dynamic = WorldSeed.Profile == WorldGenProfile.Dynamic;
        for (var cellX = minCellX; cellX <= maxCellX; cellX++)
        for (var cellZ = minCellZ; cellZ <= maxCellZ; cellZ++)
        {
            if (!TryGetStack(cellX, cellZ, out var centerX, out var centerZ, out var top)) continue;
            var dx = x - centerX;
            var dz = z - centerZ;
            var distanceSquared = dx * dx + dz * dz;
            if (distanceSquared > radius * radius) continue;
            // The archipelago shelf lays a whole chain in the shallow band; it grows no land, so no stack
            // stands on it. Decided at the site's center, so a stack is whole or absent.
            if (dynamic && ArchipelagoShelf.Weight(centerX, centerZ) > 0f) continue;
            // Nor in a river's mouth, which it would dam
            if (dynamic && WaterBodies.InRiverMouth(centerX, centerZ)) continue;
            var tapered = dynamic
                ? top - IrregularDrop(cellX, cellZ, dx, dz)
                : top - (int)MathF.Sqrt(distanceSquared);
            if (tapered > best) best = tapered;
        }
        return best;
    }

    /// <summary>
    /// How far below its site's top a Dynamic stack column sits, (dx, dz) off the center: the
    /// distance is measured across a per-site stretched, turned ellipse and scaled by a per-site
    /// steepness, so a stack is a leaning slab or a stubby pillar instead of the same cone
    /// everywhere. The center keeps the top and every other column sits at least a block lower.
    /// </summary>
    internal static int IrregularDrop(int cellX, int cellZ, int dx, int dz)
    {
        if (dx == 0 && dz == 0) return 0;

        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ 0x57AC);
        var heading = SplitMix64.Unit(h, 4) * MathF.PI;
        var stretch = MathUtils.Lerp(1f, WorldFeatureConfig.SeaStackMaxStretch, SplitMix64.Unit(h, 5));
        var steepness = MathUtils.Lerp(WorldFeatureConfig.SeaStackMinSteepness,
            WorldFeatureConfig.SeaStackMaxSteepness, SplitMix64.Unit(h, 6));
        var cos = MathF.Cos(heading);
        var sin = MathF.Sin(heading);
        var along = dx * cos + dz * sin;
        var across = (dz * cos - dx * sin) * stretch;
        var drop = (int)MathF.Round(MathF.Sqrt(along * along + across * across) * steepness);
        return Math.Max(1, drop);
    }

    /// <summary>
    /// The stack a cell holds: its center column (jittered inside the cell) and its top height
    /// (above the waterline), or false for the many cells without one.
    /// </summary>
    public static bool TryGetStack(int cellX, int cellZ, out int x, out int z, out int top)
    {
        x = 0;
        z = 0;
        top = 0;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ 0x57AC);
        if ((SplitMix64.Mix(h) >> 40) * (1f / (1 << 24)) >= WorldFeatureConfig.SeaStackChance) return false;

        var span = (ulong)(1 << WorldFeatureConfig.SeaStackCellShift);
        x = (cellX << WorldFeatureConfig.SeaStackCellShift) + (int)(SplitMix64.Mix(h + 1) % span);
        z = (cellZ << WorldFeatureConfig.SeaStackCellShift) + (int)(SplitMix64.Mix(h + 2) % span);
        var tops = WorldFeatureConfig.SeaStackMaxHeight - WorldFeatureConfig.SeaStackMinHeight + 1;
        top = WorldGenerationConfig.SeaLevel + WorldFeatureConfig.SeaStackMinHeight
              + (int)(SplitMix64.Mix(h + 3) % (ulong)tops);
        return true;
    }
}
