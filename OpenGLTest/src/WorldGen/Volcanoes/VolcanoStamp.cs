using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>Owns the crater funnel, the dungeon (its shaft and rooms) and the chamber it leads into on both fills.
/// The ordinary fill/edit hooks do not apply to fresh chunk generation.</summary>
internal static class VolcanoStamp
{
    internal static readonly ushort LavaBlock = ContentRegistry.RequireBlock("lava").Id;
    private static readonly ushort Lining = ContentRegistry.RequireBlock("charred_stone").Id;
    private static readonly ushort Magma = ContentRegistry.RequireBlock("magma_block").Id;
    private static readonly ushort Chest = ContentRegistry.RequireBlock("volcanic_chest").Id;

    private static readonly ushort Slab = ContentRegistry.RequireBlock("charred_stone_slab").Id;
    private static readonly ushort Wall = ContentRegistry.RequireBlock("charred_stone_wall").Id;
    private static readonly ushort Waystone = ContentRegistry.RequireBlock("waystone_volcano").Id;
    private static readonly ushort WaystoneUpper = ContentRegistry.RequireBlock("waystone_volcano_upper").Id;
    private static readonly ushort Brick = ContentRegistry.RequireBlock("charred_bricks").Id;
    private static readonly ushort Paving = ContentRegistry.RequireBlock("cobbled_charred_stone").Id;
    private static readonly ushort Basalt = ContentRegistry.RequireBlock("basalt").Id;
    private static readonly ushort Obsidian = ContentRegistry.RequireBlock("obsidian").Id;
    private static readonly ushort Lantern = ContentRegistry.RequireBlock("lantern").Id;

    internal static StampBand WriteBand() => new(
        Math.Min(VolcanoShape.ChamberBottom, VolcanoShape.ShaftBottom),
        (int)WorldGenerationConfig.VolcanoMaxSummit - WorldGenerationConfig.VolcanoCraterDrop);

    /// <summary>The block an owned cell kind is stamped as.</summary>
    internal static ushort BlockOf(VolcanoCell kind) => kind switch
    {
        VolcanoCell.Lava => LavaBlock,
        VolcanoCell.Air => BlockType.Air,
        VolcanoCell.Magma => Magma,
        VolcanoCell.Chest => Chest,
        VolcanoCell.Slab => Slab,
        VolcanoCell.Wall => Wall,
        VolcanoCell.Waystone => Waystone,
        VolcanoCell.WaystoneUpper => WaystoneUpper,
        VolcanoCell.Brick => Brick,
        VolcanoCell.Paving => Paving,
        VolcanoCell.Basalt => Basalt,
        VolcanoCell.Obsidian => Obsidian,
        VolcanoCell.Lantern => Lantern,
        _ => Lining
    };

    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int x0, int y0, int z0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        // Every owned XZ point is within VolcanoShape.DeepReach blocks of its site's axis. The chunk-center
        // offset is < 11, so one cone lookup catches it (minimum cone radius 220).
        var site = VolcanoSites.At(x0 + (Chunk.Size - 1) * 0.5f,
            z0 + (Chunk.Size - 1) * 0.5f);
        if (!site.Exists) return;
        var maxX = x0 + Chunk.Size - 1;
        var maxZ = z0 + Chunk.Size - 1;
        var dx = MathF.Max(x0 - site.X, MathF.Max(0f, site.X - maxX));
        var dz = MathF.Max(z0 - site.Z, MathF.Max(0f, site.Z - maxZ));
        var calderaBand = y0 <= site.Floor
            && y0 + Chunk.Size - 1 >= site.Floor - WorldGenerationConfig.VolcanoFunnelDepth
                - WorldGenerationConfig.VolcanoLiningThickness;
        var calderaBox = calderaBand && dx * dx + dz * dz < site.CraterRadius * site.CraterRadius;
        if (!calderaBox && !VolcanoShape.InDeepBox(site, x0, y0, z0, maxX, y0 + Chunk.Size - 1, maxZ))
            return;
        var first = Math.Max(y0, VolcanoShape.ChamberBottom);
        var last = Math.Min(y0 + Chunk.Size - 1, site.Floor);
        if (first > last) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var wx = x0 + x;
            var wz = z0 + z;
            var chamberX = (long)wx - site.Deep.AxisX;
            var chamberZ = (long)wz - site.Deep.AxisZ;
            if (!VolcanoShape.InCrater(site, wx, wz)
                && (!site.Deep.Exists || Math.Abs(chamberX) > VolcanoShape.DeepReach
                    || Math.Abs(chamberZ) > VolcanoShape.DeepReach)) continue;
            var surface = column.Heights[(x << Chunk.SizeShift) | z];
            for (var wy = first; wy <= last; wy++)
            {
                var kind = VolcanoShape.Classify(site, wx, wy, wz, surface);
                if (kind == VolcanoCell.None) continue;
                var i = Chunk.Idx(x, wy - y0, z);
                blocks[i] = BlockOf(kind);
                if (kind == VolcanoCell.Chest)
                {
                    // The chest's facing and depth tier ride its state byte, so a chunk without one gets one
                    state ??= new byte[Chunk.BlockCount];
                    state[i] = VolcanoShaft.ChestStateAt(site, wx, wy, wz);
                }
                else if (state is not null) state[i] = 0;
            }
        }
    }
}
