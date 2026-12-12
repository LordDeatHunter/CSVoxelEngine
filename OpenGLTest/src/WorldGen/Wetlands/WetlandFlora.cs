using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Wetlands;

/// <summary>
/// The wetlands' own flora, stamped after the trees over every swamp and mangrove column (the stored, dithered
/// <see cref="ColumnData.Biomes"/>): lily pads on a pool's surface, reeds standing in its shallows and on a hummock at
/// its edge, ferns, tall ferns and grass on the hummocks, and, in a mangrove, roots tangled into the water surface
/// beside the mangrove's wood. Every write goes into air (or a shallow water cell a reed or a root tangle takes) and is
/// a per-column hash of (x, z) and the seed over this chunk's own blocks and the pure column data, so chunks agree
/// without shared state. The ocean's sea-level water is not a pool here: only wetland columns are visited, and the
/// plain <see cref="LilyPadGenerator"/> never takes sea-level water, so a pool's pads come from here alone.
/// </summary>
internal static class WetlandFlora
{
    private const int Salt = 0x5741_4D50; // WAMP

    private static readonly ushort LilyPad = ContentRegistry.RequireBlock("lily_pad").Id;
    private static readonly ushort Reed = ContentRegistry.RequireBlock("reed").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort TallFern = ContentRegistry.RequireBlock("tall_fern").Id;
    private static readonly ushort TallFernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;
    private static readonly ushort MangroveRoots = ContentRegistry.RequireBlock("mangrove_roots").Id;
    private static readonly ushort MangroveLog = ContentRegistry.RequireBlock("mangrove_log").Id;

    /// <summary>Every world y <see cref="Stamp"/> can write in a chunk over <paramref name="column"/>: from the cell over
    /// the lowest ground up to two over the higher of the highest ground and the highest water.</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight + 1, Math.Max(column.MaxHeight, column.MaxWaterLevel) + 2);

    /// <summary>Stamps the wetland flora into a chunk's blocks (see the class summary).</summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var biome = column.Biomes[ci];
            if (!Wetland.IsWetland(biome)) continue;
            var height = column.Heights[ci];
            var level = column.WaterLevel[ci];
            var h = SplitMix64.Hash(worldX0 + x, worldZ0 + z, WorldGenerationConfig.Seed ^ Salt);
            if (level == WorldGenerationConfig.SeaLevel && height < level)
                StampPool(blocks, x, z, height, level, worldY0, biome, h);
            else
                StampHummock(blocks, x, z, height, worldX0, worldY0, worldZ0, h);
        }
    }

    // A flooded column: a mangrove's root tangle at the surface beside its wood, a reed in the shallows, or a lily pad
    private static void StampPool(ushort[] blocks, int x, int z, int height, int level, int worldY0, Biome biome,
        ulong h)
    {
        var surface = level - worldY0;
        if (biome == Biome.Mangrove && (uint)surface < Chunk.Size
            && blocks[Chunk.Idx(x, surface, z)] == TerrainGenerator.SeaBlock
            && BesideMangroveWood(blocks, x, surface, z)
            && SplitMix64.Unit(h, 0) < WetlandConfig.MangroveRootTangleChance)
        {
            blocks[Chunk.Idx(x, surface, z)] = MangroveRoots;
            return;
        }

        var bottom = height + 1 - worldY0;
        if (level - height <= WetlandConfig.ReedMaxDepth && (uint)bottom < Chunk.Size
            && blocks[Chunk.Idx(x, bottom, z)] == TerrainGenerator.SeaBlock
            && SplitMix64.Unit(h, 1) < WetlandConfig.ReedChance)
        {
            blocks[Chunk.Idx(x, bottom, z)] = Reed;
            return;
        }

        var pad = surface + 1;
        if ((uint)pad < Chunk.Size && (uint)surface < Chunk.Size
            && blocks[Chunk.Idx(x, surface, z)] == TerrainGenerator.SeaBlock
            && blocks[Chunk.Idx(x, pad, z)] == BlockType.Air
            && SplitMix64.Unit(h, 2) < WetlandConfig.LilyPadChance)
            blocks[Chunk.Idx(x, pad, z)] = LilyPad;
    }

    // Whether a face neighbor of the cell in this chunk holds the mangrove's wood
    private static bool BesideMangroveWood(ushort[] blocks, int x, int y, int z) =>
        (x > 0 && blocks[Chunk.Idx(x - 1, y, z)] == MangroveLog)
        || (x < Chunk.Size - 1 && blocks[Chunk.Idx(x + 1, y, z)] == MangroveLog)
        || (z > 0 && blocks[Chunk.Idx(x, y, z - 1)] == MangroveLog)
        || (z < Chunk.Size - 1 && blocks[Chunk.Idx(x, y, z + 1)] == MangroveLog);

    // A dry column: on grass or mud, a reed at a pool's edge, else a tall fern, a fern or grass
    private static void StampHummock(ushort[] blocks, int x, int z, int height, int worldX0, int worldY0, int worldZ0,
        ulong h)
    {
        var ly = height + 1 - worldY0;
        if (ly < 1 || ly >= Chunk.Size || blocks[Chunk.Idx(x, ly, z)] != BlockType.Air) return;
        var ground = blocks[Chunk.Idx(x, ly - 1, z)];
        if (ground != TerrainGenerator.SurfaceBlock && ground != TerrainGenerator.MudBlock) return;
        if (SplitMix64.Unit(h, 3) >= WetlandConfig.HummockCoverChance) return;

        var wx = worldX0 + x;
        var wz = worldZ0 + z;
        if (AtPoolEdge(wx, wz) && SplitMix64.Unit(h, 4) < WetlandConfig.ReedChance)
        {
            blocks[Chunk.Idx(x, ly, z)] = Reed;
            return;
        }

        var roll = SplitMix64.Unit(h, 5);
        if (roll < WetlandConfig.HummockTallFernShare && ly + 1 < Chunk.Size
            && blocks[Chunk.Idx(x, ly + 1, z)] == BlockType.Air)
        {
            blocks[Chunk.Idx(x, ly, z)] = TallFern;
            blocks[Chunk.Idx(x, ly + 1, z)] = TallFernTop;
            return;
        }
        blocks[Chunk.Idx(x, ly, z)] = roll < WetlandConfig.HummockTallFernShare + WetlandConfig.HummockFernShare
            ? Fern
            : FoliageGenerator.GrassTuftBlock;
    }

    // Whether a face neighbor of the column is a sea-level pool (its ground under its water), read from the pure
    // column data, so a neighbor across a chunk border answers the same from either side
    private static bool AtPoolEdge(int x, int z) =>
        IsPool(x - 1, z) || IsPool(x + 1, z) || IsPool(x, z - 1) || IsPool(x, z + 1);

    private static bool IsPool(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return column.WaterLevel[i] == WorldGenerationConfig.SeaLevel && column.Heights[i] < column.WaterLevel[i];
    }
}
