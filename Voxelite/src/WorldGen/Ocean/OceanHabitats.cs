using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>Generated Dynamic sea-floor materials and finite, water-closed coral mounds.</summary>
internal static class OceanHabitats
{
    private const int CoralSiteSalt = 0x4F434F52; // OCOR; distinct from OCOL and OCRK.

    internal static StampBand WriteBand() => new(
        (int)(WorldGenerationConfig.DynamicOceanFloorHeight - WorldGenerationConfig.DynamicTrenchDepth
              - WorldGenerationConfig.DynamicAbyssDepth),
        WorldGenerationConfig.SeaLevel - 1);

    /// <summary>Uses the one fill-owned corner field after rocks, on normal and probe paths.</summary>
    internal static void Stamp(ushort[] blocks, byte[]? state, ColumnData column,
        int worldX0, int worldY0, int worldZ0, in OceanHabitatField field)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled) return;
        var coral = OceanHabitatBlocks.Coral;
        var rose = OceanHabitatBlocks.Rose;
        var blue = OceanHabitatBlocks.Blue;
        var moss = OceanHabitatBlocks.SeaMoss;
        var glow = OceanHabitatBlocks.GlowMoss;
        var water = TerrainGenerator.SeaBlock;

        // Dress the visible solid h. Rock columns already occupying h+1 keep their host.
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var floorY = column.Heights[ci];
            var habitat = field.Classify(true, column.Biomes[ci] == Biome.Ocean,
                column.WaterLevel[ci], floorY, x + 0.5f, z + 0.5f);
            var material = OceanFloorMaterials.Select(habitat, field.Sample(x + 0.5f, z + 0.5f),
                WorldGenerationConfig.SeaLevel - floorY);
            if (material == OceanFloorMaterial.None || !OceanFloorMaterials.Covers(worldX0 + x, worldZ0 + z))
                continue;
            // Whatever cover the sediment stamp (or the base fill) left is the host; anything else
            // at the floor (ore, salt, a structure) is not dressed
            var floorLocal = floorY - worldY0;
            if ((uint)floorLocal >= Chunk.Size) continue;
            var host = blocks[Chunk.Idx(x, floorLocal, z)];
            if (!OceanSediments.IsFloorBlock(host)) continue;
            var replacement = material switch
            {
                OceanFloorMaterial.Coral => coral,
                OceanFloorMaterial.SeaMoss => moss,
                _ => glow,
            };
            TryDressFloor(blocks, state, x, z, floorY, worldY0, host, water, replacement);
        }

        // The second pass sees the complete supported reef substrate, independent of X/Z order.
        for (var x = 1; x < Chunk.Size - 1; x++)
        for (var z = 1; z < Chunk.Size - 1; z++)
        {
            var floorY = column.Heights[(x << Chunk.SizeShift) | z];
            var ly = floorY - worldY0;
            if (ly < 0 || ly + 3 >= Chunk.Size || floorY + 3 > WorldGenerationConfig.SeaLevel - 2
                || blocks[Chunk.Idx(x, ly, z)] != coral) continue;
            var hash = SplitMix64.Hash(worldX0 + x, worldZ0 + z,
                WorldGenerationConfig.Seed ^ CoralSiteSalt);
            if (SplitMix64.Unit(hash, 0) >= WorldFeatureConfig.OceanCoralMoundChance) continue;
            var color = SplitMix64.Unit(hash, 1) < 0.5f ? rose : blue;
            TryWriteCoralMound(blocks, state, column.Heights, x, z, floorY, worldY0,
                coral, water, color);
        }
    }

    /// <summary>Whole single-cell floor preflight; the overlying cell must be source water.</summary>
    internal static bool TryDressFloor(ushort[] blocks, byte[]? state, int x, int z,
        int floorY, int worldY0, ushort floorHost, ushort water, ushort replacement)
    {
        var ly = floorY - worldY0;
        if ((uint)x >= Chunk.Size || (uint)z >= Chunk.Size || ly < 0 || ly + 1 >= Chunk.Size
            || floorY < WriteBand().Min || floorY + 1 >= WorldGenerationConfig.SeaLevel)
            return false;
        var floor = Chunk.Idx(x, ly, z);
        var above = Chunk.Idx(x, ly + 1, z);
        if (blocks[floor] != floorHost || state is not null && state[floor] != 0
            || blocks[above] != water || state is not null && state[above] != 0) return false;
        blocks[floor] = replacement;
        if (state is not null) state[floor] = 0;
        return true;
    }

    /// <summary>Preflights five actual floor supports and seven source-water targets before any write.</summary>
    internal static bool TryWriteCoralMound(ushort[] blocks, byte[]? state,
        ReadOnlySpan<int> heights, int x, int z,
        int floorY, int worldY0, ushort coralHost, ushort water, ushort color)
    {
        var ly = floorY - worldY0;
        if (heights.Length != Chunk.Size * Chunk.Size
            || x <= 0 || x >= Chunk.Size - 1 || z <= 0 || z >= Chunk.Size - 1
            || ly < 0 || ly + 3 >= Chunk.Size || floorY < WriteBand().Min
            || floorY + 3 > WorldGenerationConfig.SeaLevel - 2) return false;
        if (heights[(x << Chunk.SizeShift) | z] != floorY) return false;

        Span<int> sideTargets = stackalloc int[4];
        Span<int> sideLevels = stackalloc int[4];
        for (var side = 0; side < 4; side++)
        {
            var sx = x + (side == 0 ? -1 : side == 1 ? 1 : 0);
            var sz = z + (side == 2 ? -1 : side == 3 ? 1 : 0);
            var sideY = heights[(sx << Chunk.SizeShift) | sz];
            if (sideY != floorY && sideY != floorY + 1) return false;
            var support = Chunk.Idx(sx, sideY - worldY0, sz);
            var target = Chunk.Idx(sx, sideY - worldY0 + 1, sz);
            if (blocks[support] != coralHost || state is not null && state[support] != 0
                || blocks[target] != water || state is not null && state[target] != 0) return false;
            sideTargets[side] = target;
            sideLevels[side] = sideY - floorY;
        }
        var centerSupport = Chunk.Idx(x, ly, z);
        if (blocks[centerSupport] != coralHost || state is not null && state[centerSupport] != 0)
            return false;
        for (var step = 1; step <= 3; step++)
        {
            var target = Chunk.Idx(x, ly + step, z);
            if (blocks[target] != water || state is not null && state[target] != 0) return false;
        }
        // All seven targets passed before this point; write each layer from low to high.
        for (var step = 1; step <= 3; step++)
        {
            var center = Chunk.Idx(x, ly + step, z);
            blocks[center] = color;
            if (state is not null) state[center] = 0;
            if (step == 3) continue;
            for (var side = 0; side < 4; side++)
            {
                if (sideLevels[side] != step - 1) continue;
                var target = sideTargets[side];
                blocks[target] = color;
                if (state is not null) state[target] = 0;
            }
        }
        return true;
    }
}
