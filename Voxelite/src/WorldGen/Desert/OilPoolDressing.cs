using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// What an oil pool (<see cref="OilPools"/>) leaves on the sand round it: the bed under the oil (two cells where it stands
/// two or more deep, so a cut shows the stain going down) and a ragged rim <see cref="OilPoolConfig.RimStainWidth"/> past
/// its edge turn to <c>tar_sand</c>, and <see cref="OilPoolConfig.DressedShare"/> of the pools have a bone pile or a dead
/// shrub on that rim. Runs on a generation worker right after the fluids fill, before the trees and the flora (which find
/// the dressed cell taken). Writes only this chunk's own cells and reads only the column data and the pure site.
/// </summary>
public static class OilPoolDressing
{
    private const int StainSalt = 0x011D;

    /// <summary>The tar-stained sand of a pool's bed and rim; also the plug the fill writes where oil could spill.</summary>
    public static readonly ushort TarBlock = ContentRegistry.RequireBlock("tar_sand").Id;

    private static readonly ushort BonePile = ContentRegistry.RequireBlock("bone_pile").Id;
    private static readonly ushort DeadShrub = ContentRegistry.RequireBlock("dead_shrub").Id;

    /// <summary>Stains the bed and rim of every pool reaching the chunk whose minimum corner is (worldX0, worldY0,
    /// worldZ0), and sets its dressing when that falls in the chunk.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (!OilPools.Meets(worldX0, worldZ0, worldX0 + Chunk.SizeMask, worldZ0 + Chunk.SizeMask)) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var wx = worldX0 + x;
            var wz = worldZ0 + z;
            if (!OilPools.TryGetWritten(wx, wz, out var site)) continue;
            var local = (x << Chunk.SizeShift) | z;
            var height = column.Heights[local];
            if (column.OilPool[local])
            {
                var depth = column.WaterLevel[local] - height;
                for (var d = 0; d < (depth >= 2 ? 2 : 1); d++)
                    Stain(blocks, x, height - d - worldY0, z);
                continue;
            }
            if (!IsStained(site, wx, wz)) continue;
            Stain(blocks, x, height - worldY0, z);
            if (DressingAt(site, out var dx, out var dz, out var block) && dx == wx && dz == wz)
                Set(blocks, x, height + 1 - worldY0, z, block);
        }
    }

    /// <summary>Whether the dry column (x, z) of <paramref name="site"/> lies on its tar-stained rim: within
    /// <see cref="OilPoolConfig.RimStainWidth"/> of the oil's edge, pushed in and out per column, so the stain frays.</summary>
    public static bool IsStained(BowlPool site, int x, int z)
    {
        var past = site.Past(x, z);
        if (past < 0f) return false;
        return past < OilPoolConfig.RimStainWidth
               + OilPoolConfig.RimStainJitter * (2f * SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ StainSalt), 0) - 1f);
    }

    /// <summary>
    /// The pool's dressing, if it has one: a bone pile or a dead shrub on the first stained rim column met walking out
    /// from the center along a hashed heading. A pure function of the site.
    /// </summary>
    public static bool DressingAt(BowlPool site, out int x, out int z, out ushort block)
    {
        x = z = 0;
        block = 0;
        if (SplitMix64.Unit(site.Hash, 20) >= OilPoolConfig.DressedShare) return false;
        block = SplitMix64.Unit(site.Hash, 21) < OilPoolConfig.BoneShare ? BonePile : DeadShrub;
        var heading = SplitMix64.Unit(site.Hash, 22) * MathF.Tau;
        var (cos, sin) = (MathF.Cos(heading), MathF.Sin(heading));
        for (var r = 0f; r <= site.Reach; r += 0.5f)
        {
            x = site.X + (int)MathF.Round(cos * r);
            z = site.Z + (int)MathF.Round(sin * r);
            if (!site.IsFluid(x, z) && IsStained(site, x, z)) return true;
        }
        return false;
    }

    // Stains a solid ground cell, never air or a fluid
    private static void Stain(ushort[] blocks, int x, int ly, int z)
    {
        if ((uint)ly >= Chunk.Size) return;
        var i = Chunk.Idx(x, ly, z);
        if (blocks[i] == BlockType.Air || BlockType.IsFluid(blocks[i])) return;
        blocks[i] = TarBlock;
    }

    // Sets the dressing into air over stained ground
    private static void Set(ushort[] blocks, int x, int ly, int z, ushort block)
    {
        if ((uint)ly >= Chunk.Size || ly == 0) return;
        var i = Chunk.Idx(x, ly, z);
        if (blocks[i] != BlockType.Air || blocks[Chunk.Idx(x, ly - 1, z)] != TarBlock) return;
        blocks[i] = block;
    }
}
