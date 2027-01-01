using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// The vines on a mega arch whose site rolled them (<see cref="MegaArch.Vines"/>, only where the climate is mild and
/// moist): strands of hanging moss or jungle vine under the roof's underside (each cell hangs from the one above it, the
/// top one from the rock), and <c>cliff_vine</c> down the roof's outer walls (each attached to the rock behind it, its
/// state byte its facing away from the wall). Every strand is a function of the arch and the column alone: it starts
/// on a cell of the arch's rock (<see cref="MegaArch.Contains"/>) with open air under or beside it, runs down only
/// through cells off the rock, and stops <see cref="MegaArchConfig.VineClearance"/> over the water's level or the
/// column's ground, so every chunk of a strand decides its own cells alike. Never written into anything but air.
/// </summary>
internal static class MegaArchVines
{
    private const int HangSalt = 0x4D564831; // "MVH1"
    private const int SideSalt = 0x4D565331; // "MVS1"

    private static readonly ushort Moss = ContentRegistry.RequireBlock("hanging_moss").Id;
    private static readonly ushort Jungle = ContentRegistry.RequireBlock("jungle_vine").Id;
    private static readonly ushort Cliff = ContentRegistry.RequireBlock("cliff_vine").Id;

    // The four walls a side strand may hang on, in a fixed order: the step to the wall and the facing the vine takes
    // (the wall face's outward normal, as CliffVineGenerator's)
    private static readonly (int Dx, int Dz, byte Facing)[] Walls = [(1, 0, 2), (-1, 0, 3), (0, 1, 0), (0, -1, 1)];

    [ThreadStatic] private static List<MegaArch>? _arches;

    /// <summary>The hanging block a vine kind uses under the spans.</summary>
    internal static ushort HangingBlock(MegaArchVineKind kind) => kind == MegaArchVineKind.Jungle ? Jungle : Moss;

    /// <summary>
    /// How many cells the strand under the roof of column (x, z) hangs, from <paramref name="under"/> - 1 down, over a
    /// column whose ground is <paramref name="ground"/>; 0 for none.
    /// </summary>
    internal static int HangLength(MegaArch arch, int x, int z, int under, int ground)
    {
        var h = SplitMix64.Hash(x, z, (int)arch.Hash ^ HangSalt);
        if (SplitMix64.Unit(h, 0) >= MegaArchConfig.HangChance * arch.VineDensity) return 0;
        var span = MegaArchConfig.HangMaxLength - MegaArchConfig.HangMinLength + 1;
        var length = MegaArchConfig.HangMinLength + (int)(SplitMix64.Unit(h, 1) * span);
        var bottom = Bottom(arch, ground);
        var n = 0;
        for (var y = under - 1; n < length && y > bottom && !arch.Contains(x, y, z); y--) n++;
        return n;
    }

    /// <summary>
    /// The strand down the wall beside column (x, z) toward <paramref name="wall"/> (an index into the wall table):
    /// its top cell and how many cells it runs down; 0 for none. It starts one cell under the wall column's roof top
    /// (so the grass on the deck stays bare) where column (x, z) is off the roof.
    /// </summary>
    internal static (int Top, int Length) SideStrand(MegaArch arch, int x, int z, int wall, int ground)
    {
        var (dx, dz, _) = Walls[wall];
        if (arch.RoofSpan(x, z, out _, out _) || !arch.RoofSpan(x + dx, z + dz, out _, out var top)) return (0, 0);
        var h = SplitMix64.Hash(x * 4 + wall, z, (int)arch.Hash ^ SideSalt);
        if (SplitMix64.Unit(h, 0) >= MegaArchConfig.SideChance * arch.VineDensity) return (0, 0);
        var span = MegaArchConfig.SideMaxLength - MegaArchConfig.SideMinLength + 1;
        var length = MegaArchConfig.SideMinLength + (int)(SplitMix64.Unit(h, 1) * span);
        var bottom = Bottom(arch, ground);
        var start = top - 1;
        var n = 0;
        for (var y = start; n < length && y > bottom && arch.Contains(x + dx, y, z + dz) && !arch.Contains(x, y, z); y--)
            n++;
        return (start, n);
    }

    /// <summary>Stamps the vines of every arch meeting this chunk column into the chunk's air.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0,
        int worldZ0)
    {
        var arches = _arches ??= new List<MegaArch>();
        arches.Clear();
        if (!MegaArchSites.ArchesMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + Chunk.Size, worldZ0 + Chunk.Size, arches))
            return;
        foreach (var arch in arches)
        {
            if (arch.Vines == MegaArchVineKind.None) continue;
            var hanging = HangingBlock(arch.Vines);
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = worldX0 + x;
                var wz = worldZ0 + z;
                if (wx < arch.MinX - 1 || wx > arch.MaxX + 1 || wz < arch.MinZ - 1 || wz > arch.MaxZ + 1) continue;
                var ground = column.UndergroundTop((x << Chunk.SizeShift) | z);
                if (arch.RoofSpan(wx, wz, out var under, out _))
                {
                    var length = HangLength(arch, wx, wz, under, ground);
                    for (var y = under - 1; y >= under - length; y--)
                        Write(blocks, ref state, x, y - worldY0, z, hanging, 0);
                    continue;
                }
                for (var w = 0; w < Walls.Length; w++)
                {
                    var (top, length) = SideStrand(arch, wx, wz, w, ground);
                    for (var y = top; y > top - length; y--)
                        Write(blocks, ref state, x, y - worldY0, z, Cliff, Walls[w].Facing);
                    // A corner cell keeps the first wall that holds it
                    if (length > 0) break;
                }
            }
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write in the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>): over the lowest floor of an arch meeting it, up to the highest top.</summary>
    internal static StampBand WriteBand(int worldX0, int worldZ0)
    {
        var arches = _arches ??= new List<MegaArch>();
        arches.Clear();
        if (!MegaArchSites.ArchesMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + Chunk.Size, worldZ0 + Chunk.Size, arches))
            return new StampBand(1, 0);
        int min = int.MaxValue, max = int.MinValue;
        foreach (var arch in arches)
        {
            if (arch.Vines == MegaArchVineKind.None) continue;
            min = Math.Min(min, arch.FloorY + 1);
            max = Math.Max(max, arch.Top);
        }
        return min > max ? new StampBand(1, 0) : new StampBand(min, max);
    }

    // The lowest cell a strand may not reach: VineClearance over the water's level or the ground, whichever is higher
    private static int Bottom(MegaArch arch, int ground) =>
        Math.Max(arch.Wet ? arch.FloorY : ground, ground) + MegaArchConfig.VineClearance - 1;

    private static void Write(ushort[] blocks, ref byte[]? state, int x, int ly, int z, ushort block, byte facing)
    {
        if ((uint)ly >= Chunk.Size) return;
        var i = Chunk.Idx(x, ly, z);
        if (blocks[i] != BlockType.Air) return;
        blocks[i] = block;
        if (facing != 0) (state ??= new byte[Chunk.BlockCount])[i] = facing;
    }
}
