using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Glow mushrooms: a dim light on deep cave floors. A cell at least
/// <see cref="WorldFeatureConfig.GlowMushroomMinDepth"/> under the column's height whose own cell and headroom are
/// air and whose floor is solid may take one: a cave floor, never the surface. A Legacy world decides it per column
/// from a pure hash of (x, z) and the seed, one in a chunk's column (what it always generated); a Dynamic world grows
/// them in patches by cave biome (<see cref="GlowMushroomPatches"/>), so most caves hold none and the fungal caves
/// the most. The far LOD shows none.
/// </summary>
public static class GlowMushroomGenerator
{
    /// <summary>Block this generator stamps; resolved once in the static constructor.</summary>
    public static readonly ushort MushroomBlock;

    static GlowMushroomGenerator() => MushroomBlock = ContentRegistry.RequireBlock("glow_mushroom").Id;

    /// <summary>Whether the column (x, z) carries a mushroom, before the terrain checks.</summary>
    public static bool TryGetMushroom(int x, int z)
    {
        var h = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ 0x6105);
        return (SplitMix64.Mix(h) >> 40) * (1f / (1 << 24)) < WorldFeatureConfig.GlowMushroomChance;
    }

    /// <summary>The self-contained pass: a Dynamic world classifies the chunk's cave biomes into a fresh map first.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic)
        {
            StampColumns(blocks, column, worldX0, worldY0, worldZ0);
            return;
        }
        var map = new CaveBiomeMap();
        StampPatches(blocks, column, CaveBiomes.Fill(map, column, worldX0, worldY0, worldZ0) ? map : null,
            worldX0, worldY0, worldZ0);
    }

    /// <summary>The pass of the world's profile, reading the chunk's cave biomes from <paramref name="caves"/>
    /// (null: every cell plain).</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, CaveBiomeMap? caves, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            StampPatches(blocks, column, caves, worldX0, worldY0, worldZ0);
        else
            StampColumns(blocks, column, worldX0, worldY0, worldZ0);
    }

    /// <summary>
    /// The Dynamic pass: every deep cave floor cell (air over a solid cell, with air above, at least
    /// <see cref="WorldFeatureConfig.GlowMushroomMinDepth"/> under the column's height) that
    /// <see cref="GlowMushroomPatches.Has"/> admits for its cave biome takes a mushroom. Runs after the carvers and
    /// the water, so a flooded cave stays bare.
    /// </summary>
    public static void StampPatches(ushort[] blocks, ColumnData column, CaveBiomeMap? caves,
        int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var height = column.UndergroundTop((x << Chunk.SizeShift) | z);
            var top = Math.Min(height - WorldFeatureConfig.GlowMushroomMinDepth, worldY0 + Chunk.Size - 2);
            for (var y = top; y > worldY0; y--)
            {
                var i = Chunk.Idx(x, y - worldY0, z);
                if (blocks[i] != BlockType.Air) continue;
                if (!BlockType.IsSolid(blocks[i - Chunk.Size])) continue;
                if (blocks[i + Chunk.Size] != BlockType.Air) continue;
                var biome = caves is null ? CaveBiome.Plain : (CaveBiome)caves.Cells[i];
                if (GlowMushroomPatches.Has(worldX0 + x, y, worldZ0 + z, biome)) blocks[i] = MushroomBlock;
            }
        }
    }

    /// <summary>
    /// The Legacy pass: stamps mushrooms onto deep cave floors: air over a solid cell, with air above, at least
    /// <see cref="WorldFeatureConfig.GlowMushroomMinDepth"/> under the column's height. Runs on
    /// a generation worker thread after the carvers and the water, so a flooded cave stays bare.
    /// Every test is pure, so the order is free: the hash waits for a column whose depth line
    /// reaches into the chunk.
    /// </summary>
    public static void StampColumns(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            // A funky column's hollows are open air, not a cave
            var height = column.UndergroundTop((x << Chunk.SizeShift) | z);

            // Down from the deepest cell this chunk could hold to the depth line (one short of the
            // chunk top, so the headroom read stays inside the chunk)
            var top = Math.Min(height - WorldFeatureConfig.GlowMushroomMinDepth,
                worldY0 + Chunk.Size - 2);
            // The loop below breaks at once on its first cell (ly <= 0), so nothing could be written
            if (top <= worldY0) continue;
            if (!TryGetMushroom(worldX0 + x, worldZ0 + z)) continue;

            for (var y = top; y >= worldY0; y--)
            {
                var ly = y - worldY0;
                if (ly <= 0) break;
                var i = Chunk.Idx(x, ly, z);
                if (blocks[i] != BlockType.Air) continue;
                if (!BlockType.IsSolid(blocks[i - Chunk.Size])) continue;
                if (blocks[i + Chunk.Size] != BlockType.Air) continue;
                blocks[i] = MushroomBlock;
                break;
            }
        }
    }

    /// <summary>
    /// Every world y <see cref="Stamp"/> can write in a chunk over <paramref name="column"/>: a
    /// column writes only at a y at or below its <c>top</c>, which is at most
    /// <c>height - GlowMushroomMinDepth &lt;= MaxHeight - GlowMushroomMinDepth</c>. No lower bound:
    /// a cave floor may lie at any depth.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(int.MinValue, column.MaxHeight - WorldFeatureConfig.GlowMushroomMinDepth);
}
