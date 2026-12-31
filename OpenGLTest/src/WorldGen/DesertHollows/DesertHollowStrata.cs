using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// The rock of the desert hollows (<see cref="DesertHollowColumns"/>): thin beds of red and dark red sandstone with orange
/// lines, the same at the same depth in every wall of a hollow and gently folded lower down; a cream cap on whatever stands
/// up to the plain; and on each column's lowest surface what its <see cref="BandCover"/> names. A pure function of the cell and
/// the seed.
/// </summary>
internal static class DesertHollowStrata
{
    private static readonly ushort Red = ContentRegistry.RequireBlock("red_sandstone").Id;
    private static readonly ushort DarkRed = ContentRegistry.RequireBlock("dark_red_sandstone").Id;
    private static readonly ushort Orange = ContentRegistry.RequireBlock("orange_sandstone").Id;
    private static readonly ushort Cream = ContentRegistry.RequireBlock("cream_sandstone").Id;
    private static readonly ushort Cobble = ContentRegistry.RequireBlock("cobbled_red_sandstone").Id;
    private static readonly ushort RedSand = TerrainGenerator.RedSandBlock;

    private const int SandRows = 2;
    // A top this close under the datum still carries the cap
    private const int CapReach = DesertHollowConfig.CapRows + DesertHollowConfig.NeckRows;

    /// <summary>Whether a band cover is a desert hollow's paint.</summary>
    internal static bool Paints(BandCover cover) => cover is >= BandCover.HollowRock and <= BandCover.HollowSlab;

    /// <summary>Paints the band of one column of a chunk after the fill laid it as bare rock.</summary>
    internal static void Paint(ushort[] blocks, int x, int z, int worldX, int worldZ, int lowerBoundY, int bandBase,
        UInt128 solid, BandCover cover)
    {
        var datum = bandBase + DesertHollowConfig.DatumRow;
        var from = Math.Max(lowerBoundY, bandBase);
        var to = Math.Min(lowerBoundY + Chunk.SizeMask, FunkyColumns.TopOf(bandBase, solid));
        if (from > to) return;
        var fold = 2f * ValueLattice.Sample(worldX, 0f, worldZ, 21f, DesertHollowConfig.BedSalt) - 1f;
        var hash = SplitMix64.Hash(worldX, worldZ, WorldGenerationConfig.Seed ^ DesertHollowConfig.BedSalt);
        for (var y = from; y <= to; y++)
        {
            if (!FunkyColumns.IsSolid(bandBase, solid, y)) continue;
            blocks[Chunk.Idx(x, y - lowerBoundY, z)] = BlockAt(y, bandBase, solid, datum, cover, fold, hash);
        }
    }

    private static ushort BlockAt(int y, int bandBase, UInt128 solid, int datum, BandCover cover, float fold, ulong hash)
    {
        var above = FunkyColumns.CoverAbove(bandBase, solid, y);
        var top = y + above;
        var onGround = above < CapReach && FunkyColumns.SolidBelow(bandBase, solid, y) == int.MaxValue;
        if (onGround)
            switch (cover)
            {
                case BandCover.HollowSand when above < SandRows:
                    return RedSand;
                case BandCover.HollowRubble when above < SandRows:
                    var roll = SplitMix64.Unit(hash, 1 + above);
                    return roll < 0.5f ? Cobble : roll < 0.74f ? RedSand : roll < 0.92f ? Red : Orange;
                case BandCover.HollowSlab when above < SandRows && top < datum - CapReach:
                    return Cream;
            }
        // The cap lies under whatever sand the plain has on it
        var buried = above - (cover == BandCover.HollowSand && onGround ? SandRows : 0);
        return top >= datum - CapReach && buried < DesertHollowConfig.CapRows ? Cream : BedAt(datum - y, fold);
    }

    // The bed at a depth under the datum; deeper down the beds are folded, and darker with thin bright lines
    private static ushort BedAt(int depth, float fold)
    {
        var folded = depth + fold * MathUtils.Lerp(0.6f, 3.4f, (depth - DesertHollowConfig.MinDepth) / 14f);
        var line = SplitMix64.Unit(LayerHash((int)MathF.Floor(folded)), 0);
        var bed = SplitMix64.Unit(LayerHash((int)MathF.Floor(folded / 3f)), 1);
        if (depth < DesertHollowConfig.MaxDepth)
            return line < 0.1f ? Orange : line < 0.24f ? DarkRed : bed < 0.2f ? DarkRed : Red;
        // Sunlit upper walls of a cleft are orange, its depths dark red
        var deep = (depth - DesertHollowConfig.MaxDepth) / DesertHollowConfig.MinCleftDepth;
        if (line < 0.05f) return Cream;
        if (line < MathUtils.Lerp(0.42f, 0.14f, deep)) return Orange;
        return bed < MathUtils.Lerp(0.12f, 0.6f, deep) ? DarkRed : Red;
    }

    private static ulong LayerHash(int layer) =>
        SplitMix64.Hash(layer, 1, WorldGenerationConfig.Seed ^ DesertHollowConfig.BedSalt);
}
