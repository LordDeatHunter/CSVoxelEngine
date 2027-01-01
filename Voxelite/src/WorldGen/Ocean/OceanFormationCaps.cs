using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// Dresses the tops of the ocean's 3D rock (<see cref="OceanFormations"/>): a formation cell with
/// open source water over it, inside a noise patch, takes its column's habitat floor (coral on a
/// reef, sea moss on a meadow, glow moss in the warm deep) or the sediment flat ground would wear
/// there (none inside a rock region), so a ledge
/// reads as part of the sea floor under it instead of bare rock. Sides and undersides stay rock.
/// It only replaces formation rock of its own chunk, above the column's floor.
/// </summary>
internal static class OceanFormationCaps
{
    /// <summary>Caps this chunk's formation tops; run after the formations and the floor dressing.</summary>
    internal static void Stamp(ushort[] blocks, byte[]? state, ColumnData column,
        int worldX0, int worldY0, int worldZ0, in OceanHabitatField field)
    {
        var stone = TerrainGenerator.RockBlock;
        var charred = TerrainGenerator.CharredStoneBlock;
        var water = TerrainGenerator.SeaBlock;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var floorY = column.Heights[ci];
            var from = Math.Max(0, floorY + 1 - worldY0);
            if (from >= Chunk.Size) continue;
            var ocean = column.Biomes[ci] == Biome.Ocean;
            var habitat = field.Classify(true, ocean, column.WaterLevel[ci], floorY, x + 0.5f, z + 0.5f);
            if (habitat == OceanHabitat.None
                || TerrainNoise.OceanDetailNoise.GetNoise(worldX0 + x, worldZ0 + z) < WorldFeatureConfig.OceanFormationCapPatch)
                continue;

            var cap = CapFor(OceanFloorMaterials.Select(habitat, field.Sample(x + 0.5f, z + 0.5f),
                    WorldGenerationConfig.SeaLevel - floorY),
                OceanSediments.Select(worldX0 + x, worldZ0 + z, WorldGenerationConfig.SeaLevel - floorY, 0));
            if (cap == stone) continue;
            for (var y = from; y < Chunk.Size; y++)
            {
                var index = Chunk.Idx(x, y, z);
                if (blocks[index] != stone && blocks[index] != charred) continue;
                var open = y + 1 < Chunk.Size
                    ? IsSourceWater(blocks, state, Chunk.Idx(x, y + 1, z), water)
                    // The cell over the chunk's top face belongs to the chunk above: sea water unless a formation
                    : worldY0 + y + 1 < WorldGenerationConfig.SeaLevel
                      && !OceanFormations.IsRockAt(worldX0 + x, worldY0 + y + 1, worldZ0 + z, ocean,
                          column.WaterLevel[ci], floorY);
                if (!open) continue;
                blocks[index] = cap;
                if (state is not null) state[index] = 0;
            }
        }
    }

    /// <summary>The block a formation top wears: its column's habitat floor, or the flat-ground sediment where the habitat has none.</summary>
    internal static ushort CapFor(OceanFloorMaterial material, OceanSedimentKind sediment) => material switch
    {
        OceanFloorMaterial.Coral => OceanHabitatBlocks.Coral,
        OceanFloorMaterial.SeaMoss => OceanHabitatBlocks.SeaMoss,
        OceanFloorMaterial.GlowMoss => OceanHabitatBlocks.GlowMoss,
        _ => OceanSediments.BlockFor(sediment),
    };

    private static bool IsSourceWater(ushort[] blocks, byte[]? state, int index, ushort water) =>
        blocks[index] == water && (state is null || state[index] == 0);
}
