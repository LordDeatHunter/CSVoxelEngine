using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Wild crops: clumps of <c>wild_wheat</c> on the steppe and <c>wild_barley</c> in the forest, the scenery a player
/// breaks for the plant that crafts into seeds. Each crop is <see cref="PlantClumps"/> over its own
/// <see cref="PlantClumpSpec"/> (the shared <c>WildCrop*</c> shape, its own salt), gated at the clump's center by its
/// biome so a clump grows whole or not at all. A pure function of (x, z) and the seed with no noise of its own; only
/// a dry grass column with air above takes a plant. Dynamic worlds only: the Legacy recipe stays the frozen generator.
/// </summary>
public static class WildCropGenerator
{
    /// <summary>The block each crop stamps, its clump shape and the biome its clump centers must stand in, by index.</summary>
    public static readonly ushort[] Blocks;
    public static readonly PlantClumpSpec[] Clumps;
    public static readonly Biome[] Biomes = [Biome.Steppe, Biome.Forest];

    private static readonly Func<int, int, bool>[] Gates;
    private static readonly ushort GrassBlock;

    static WildCropGenerator()
    {
        Blocks = [ContentRegistry.RequireBlock("wild_wheat").Id, ContentRegistry.RequireBlock("wild_barley").Id];
        GrassBlock = ContentRegistry.RequireBlock("grass").Id;
        Clumps = new PlantClumpSpec[Blocks.Length];
        Gates = new Func<int, int, bool>[Blocks.Length];
        for (var i = 0; i < Blocks.Length; i++)
        {
            Clumps[i] = new PlantClumpSpec(WorldFeatureConfig.WildCropCellShift, WorldFeatureConfig.WildCropRadius,
                WorldFeatureConfig.WildCropJitter, WorldFeatureConfig.WildCropMinMembers,
                WorldFeatureConfig.WildCropClumpChance, WorldFeatureConfig.WildCropEdgeDensity, 0x3D1C40 + i);
            var biome = Biomes[i];
            Gates[i] = (x, z) => TerrainGenerator.BiomeAt(x, z) == biome;
        }
    }

    /// <summary>The wild crop growing on column (x, z) before the terrain checks: its block, or 0 for none.</summary>
    public static ushort CropAt(int x, int z)
    {
        if (FeatureExclusion.Intersects(x, z, x, z)) return 0;
        for (var i = 0; i < Blocks.Length; i++)
            if (PlantClumps.TryGetMember(Clumps[i], WorldGenerationConfig.Seed, x, z, Gates[i], out _, out _))
                return Blocks[i];
        return 0;
    }

    /// <summary>
    /// Stamps the wild crops onto the surface: one block above the heightmap, into air only, and only over grass inside
    /// this chunk, off the beaches and the water columns. Runs beside the cotton, after the trees and pebbles and before
    /// the flowers and foliage, so their scatter fills in around a clump instead of eating into it.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var height = column.Heights[(x << Chunk.SizeShift) | z];
            var ly = height + 1 - worldY0;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk stamp
            if (ly < 1 || ly >= Chunk.Size) continue;
            if (blocks[Chunk.Idx(x, ly, z)] != BlockType.Air) continue;
            if (blocks[Chunk.Idx(x, ly - 1, z)] != GrassBlock) continue;
            if (TerrainGenerator.IsBeachHeight(height)) continue;
            var crop = CropAt(worldX0 + x, worldZ0 + z);
            if (crop == 0 || TerrainGenerator.IsWaterColumn(worldX0 + x, worldZ0 + z, height)) continue;
            blocks[Chunk.Idx(x, ly, z)] = crop;
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the one cell above a column height.</summary>
    internal static StampBand WriteBand(ColumnData column) => StampBand.AboveSurface(column);
}
