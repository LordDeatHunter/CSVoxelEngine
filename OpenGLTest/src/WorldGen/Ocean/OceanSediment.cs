using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// Lays the Dynamic sea floor's cover: the top <see cref="WorldFeatureConfig.OceanSedimentDepth"/>
/// cells of every sea column become what <see cref="OceanSediments.Select"/> picks for it. Only
/// the base fill's own floor (stone, gravel, sand, and the rock salt in it under soft ground) is
/// replaced, so ore, formations and structures keep their cells, and only this chunk's cells are written. A column's slope is read
/// from its own chunk's heights (one-sided at a chunk edge), so no neighbor is consulted.
/// </summary>
internal static class OceanSediment
{
    // The cover reaches a few cells under the lowest possible Dynamic floor and up to the shallowest covered one
    internal static StampBand WriteBand() => new(
        (int)(WorldGenerationConfig.DynamicOceanFloorHeight - WorldGenerationConfig.DynamicTrenchDepth
              - WorldGenerationConfig.DynamicAbyssDepth) - WorldFeatureConfig.OceanSedimentDepth,
        WorldGenerationConfig.SeaLevel - WorldFeatureConfig.OceanSedimentMinDepth);

    /// <summary>Writes this chunk's share of the cover; run after the formations and before the habitat floors.</summary>
    internal static void Stamp(ushort[] blocks, byte[]? state, ColumnData column,
        int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled) return;

        var stone = TerrainGenerator.RockBlock;
        var gravel = TerrainGenerator.GravelBlock;
        var sand = TerrainGenerator.SandBlock;
        var salt = RockSaltGenerator.SaltBlock;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var floorY = column.Heights[ci];
            var depth = WorldGenerationConfig.SeaLevel - floorY;
            var top = Math.Min(floorY - worldY0, Chunk.Size - 1);
            var bottom = Math.Max(floorY - WorldFeatureConfig.OceanSedimentDepth + 1 - worldY0, 0);
            if (top < bottom || depth < WorldFeatureConfig.OceanSedimentMinDepth
                || column.Biomes[ci] != Biome.Ocean || column.WaterLevel[ci] != WorldGenerationConfig.SeaLevel)
                continue;

            var cover = OceanSediments.BlockFor(
                OceanSediments.Select(worldX0 + x, worldZ0 + z, depth, SlopeAt(column.Heights, x, z)));
            // Rock salt lies in the bare stone: soft ground buries it, a rock column keeps it showing
            var buriesSalt = cover != stone;
            for (var y = bottom; y <= top; y++)
            {
                var index = Chunk.Idx(x, y, z);
                var id = blocks[index];
                if (id == cover || id != stone && id != gravel && id != sand && !(buriesSalt && id == salt)) continue;
                blocks[index] = cover;
                if (state is not null) state[index] = 0;
            }
        }
    }

    /// <summary>
    /// The largest height step from a column to its four neighbors inside the chunk; a neighbor
    /// across the chunk's edge is not read, so an edge column is judged by the three it has.
    /// </summary>
    internal static int SlopeAt(ReadOnlySpan<int> heights, int x, int z)
    {
        var own = heights[(x << Chunk.SizeShift) | z];
        var slope = 0;
        if (x > 0) slope = Math.Max(slope, Math.Abs(own - heights[((x - 1) << Chunk.SizeShift) | z]));
        if (x < Chunk.Size - 1) slope = Math.Max(slope, Math.Abs(own - heights[((x + 1) << Chunk.SizeShift) | z]));
        if (z > 0) slope = Math.Max(slope, Math.Abs(own - heights[(x << Chunk.SizeShift) | (z - 1)]));
        if (z < Chunk.Size - 1) slope = Math.Max(slope, Math.Abs(own - heights[(x << Chunk.SizeShift) | (z + 1)]));
        return slope;
    }
}
