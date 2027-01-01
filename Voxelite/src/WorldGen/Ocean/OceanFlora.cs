using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// The Dynamic sea's plants: kelp forests (stalks stacked from the floor, in noise patches, as tall
/// as their column's hash and the water over it allow) and seagrass meadows on the shallower floor.
/// Both are submerged plants, written only into source water (state 0) over an open floor, so the
/// water around them is untouched. A column's plant is a pure function of its position, floor and
/// the seed; a stalk crossing a chunk's top face is continued by the chunk above from the same
/// rule. Columns carrying 3D formations grow none, so a stalk never meets rock on its way up.
/// </summary>
internal static class OceanFlora
{
    private const int Salt = 0x4B454C50; // KELP

    private static FastNoiseLite Forest;
    private static FastNoiseLite Meadow;

    static OceanFlora() => Reseed();

    /// <summary>Builds the patch fields from the current seed: once statically, and again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed()
    {
        Forest = TerrainNoise.MakeNoise(217, WorldFeatureConfig.OceanKelpForestFrequency, octaves: 2);
        Meadow = TerrainNoise.MakeNoise(218, WorldFeatureConfig.OceanSeagrassMeadowFrequency, octaves: 2);
    }

    /// <summary>Writes this chunk's share of the kelp and seagrass; run after every other ocean stamp.</summary>
    internal static void Stamp(ushort[] blocks, byte[]? state, ColumnData column,
        int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled) return;

        var water = TerrainGenerator.SeaBlock;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var floorY = column.Heights[ci];
            var from = floorY + 1 - worldY0;
            if (from >= Chunk.Size || column.Biomes[ci] != Biome.Ocean
                || column.WaterLevel[ci] != WorldGenerationConfig.SeaLevel)
                continue;
            var depth = WorldGenerationConfig.SeaLevel - floorY;
            var height = PlantHeightAt(worldX0 + x, worldZ0 + z, depth, out var kelp);
            if (height == 0 || from + height <= 0
                || OceanFormations.ColumnStrength(worldX0 + x, worldZ0 + z, true, column.WaterLevel[ci], floorY, out _) > 0f)
                continue;

            var plant = kelp ? OceanHabitatBlocks.Kelp : OceanHabitatBlocks.Seagrass;
            for (var y = Math.Max(from, 0); y < Math.Min(from + height, Chunk.Size); y++)
            {
                var index = Chunk.Idx(x, y, z);
                // The stalk stands on the open floor or on its own cell below; anything else ends it
                if (blocks[index] != water || state is not null && state[index] != 0
                    || y > 0 && !Holds(blocks[Chunk.Idx(x, y - 1, z)], plant, y == from))
                    break;
                blocks[index] = plant;
            }
        }
    }

    /// <summary>
    /// The plant of a sea column with this floor depth: its height in cells (0 for none), and whether
    /// it is kelp (else one cell of seagrass). Kelp wins where both patches reach.
    /// </summary>
    internal static int PlantHeightAt(int x, int z, int depth, out bool kelp)
    {
        var hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ Salt);
        var height = KelpHeight(Forest.GetNoise(x, z), SplitMix64.Unit(hash, 0), SplitMix64.Unit(hash, 1), depth);
        kelp = height > 0;
        if (kelp) return height;
        return HasSeagrass(Meadow.GetNoise(x, z), SplitMix64.Unit(hash, 2), depth) ? 1 : 0;
    }

    /// <summary>
    /// A kelp stalk's height from its column's forest noise and two hash rolls: none outside a
    /// forest patch or its depth band, denser and taller toward the patch's heart, and always
    /// leaving <see cref="WorldFeatureConfig.OceanKelpSurfaceClearance"/> cells of open water over it.
    /// </summary>
    internal static int KelpHeight(float forestNoise, float presenceRoll, float heightRoll, int depth)
    {
        if (depth < WorldFeatureConfig.OceanKelpMinDepth || depth > WorldFeatureConfig.OceanKelpMaxDepth) return 0;
        var forest = MathUtils.SmoothStep(WorldFeatureConfig.OceanKelpForestStart,
            WorldFeatureConfig.OceanKelpForestEnd, forestNoise);
        if (forest <= 0f || presenceRoll >= WorldFeatureConfig.OceanKelpDensity * forest) return 0;

        var tallest = Math.Min(WorldFeatureConfig.OceanKelpMaxHeight,
            depth - WorldFeatureConfig.OceanKelpSurfaceClearance);
        var shortest = WorldFeatureConfig.OceanKelpMinHeight;
        if (tallest < shortest) return 0;
        return Math.Min(tallest, shortest + (int)(heightRoll * forest * (tallest - shortest + 1)));
    }

    /// <summary>Whether a column of this depth grows seagrass, from its meadow noise and a hash roll.</summary>
    internal static bool HasSeagrass(float meadowNoise, float roll, int depth)
    {
        if (depth < WorldFeatureConfig.OceanSeagrassMinDepth || depth > WorldFeatureConfig.OceanSeagrassMaxDepth)
            return false;
        var meadow = MathUtils.SmoothStep(WorldFeatureConfig.OceanSeagrassMeadowStart,
            WorldFeatureConfig.OceanSeagrassMeadowEnd, meadowNoise);
        return roll < WorldFeatureConfig.OceanSeagrassDensity * meadow;
    }

    // What may carry a plant cell: the solid floor under the lowest one, the same plant under the rest
    private static bool Holds(ushort below, ushort plant, bool lowest) =>
        lowest ? BlockType.IsSolid(below) : below == plant;
}
