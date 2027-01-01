using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.DesertRocks;

/// <summary>
/// The paint of the desert rock formations (<see cref="DesertRockColumns"/>): after the fill lays a formation's band as
/// bare rock, <see cref="Paint"/> turns every rock cell of it into sandstone strata. <see cref="BandCover.Layered"/> rock
/// (buttes, arches, cave rocks) wears beds <see cref="DesertRockConfig.LayerBlocks"/> thick, gently warped, drawn from a
/// warm palette (red, orange, dark red) or a pale one (cream and plain sandstone) by a region field, so one formation
/// reads red like a canyon butte and another pale like a Saharan arch; <see cref="BandCover.Swirled"/> rock (wave rock)
/// wears thin bands swept by a strong warp, so they curve across the swells in long red, orange and cream stripes. Sand
/// drifts onto the exposed foot. A pure function of the cell and the seed.
/// </summary>
internal static class DesertRockStrata
{
    private const int LayerSalt = 0x4C415952; // "LAYR"
    private const int RegionSalt = 0x5245474E; // "REGN"
    private const int SwirlSalt = 0x53574952; // "SWIR"
    private const int DetailSalt = 0x44455441; // "DETA"

    private static readonly ushort RedSandstone = ContentRegistry.RequireBlock("red_sandstone").Id;
    private static readonly ushort OrangeSandstone = ContentRegistry.RequireBlock("orange_sandstone").Id;
    private static readonly ushort CreamSandstone = ContentRegistry.RequireBlock("cream_sandstone").Id;
    private static readonly ushort DarkRedSandstone = ContentRegistry.RequireBlock("dark_red_sandstone").Id;

    // The palettes and their weights: the warm canyon reds, the pale Saharan creams, each one dominant hue with accent
    // beds, so a formation reads as one rock with layers rather than a candy stripe
    private static readonly (ushort Block, float Weight)[] Warm =
        [(RedSandstone, 7f), (OrangeSandstone, 2f), (DarkRedSandstone, 1.5f), (CreamSandstone, 0.6f)];
    private static readonly (ushort Block, float Weight)[] Pale =
        [(TerrainGenerator.SandstoneBlock, 6f), (CreamSandstone, 2.5f), (OrangeSandstone, 1f), (RedSandstone, 0.5f)];

    // The wave rock's stripes: a repeating run of thin beds (mostly orange and red, cream lines between), its red
    // deepened to dark red in some runs, so the bands read as regular laminae swept round the swells
    private static readonly ushort[] Stripes =
    [
        OrangeSandstone, RedSandstone, OrangeSandstone, CreamSandstone, RedSandstone, OrangeSandstone, OrangeSandstone,
        CreamSandstone,
    ];

    /// <summary>Whether a band cover is a desert formation's paint.</summary>
    internal static bool Paints(BandCover cover) => cover is BandCover.Layered or BandCover.Swirled;

    /// <summary>The block a formation's rock cell (x, y, z) wears under <paramref name="cover"/>.</summary>
    internal static ushort BlockAt(BandCover cover, int x, int y, int z)
    {
        if (cover == BandCover.Swirled)
        {
            var swirl = (ValueLattice.Sample(x, 0f, z, DesertRockConfig.WaveWarpSpacing, SwirlSalt) - 0.5f)
                        * 2f * DesertRockConfig.WaveWarpBlocks
                        + (ValueLattice.Sample(x, 0f, z, DesertRockConfig.WaveDetailSpacing, DetailSalt) - 0.5f)
                        * 2f * DesertRockConfig.WaveDetailBlocks;
            var stripe = (int)MathF.Floor(y + swirl);
            var block = Stripes[stripe & (Stripes.Length - 1)];
            var deep = SplitMix64.Unit(BandHash(stripe >> 3, SwirlSalt), 0) < 0.35f;
            return deep && block == RedSandstone ? DarkRedSandstone : block;
        }
        var warp = (ValueLattice.Sample(x, 0f, z, DesertRockConfig.LayerWarpSpacing, LayerSalt) - 0.5f)
                   * 2f * DesertRockConfig.LayerWarpBlocks;
        var band = (int)MathF.Floor((y + warp) / DesertRockConfig.LayerBlocks);
        // The region field picks one palette for a whole formation (warm the more common); only in the narrow seam
        // between two regions do the bands roll between them
        var warm = MathUtils.SmoothStep(0.36f, 0.44f, ValueLattice.Sample(x, 0f, z, DesertRockConfig.RegionSpacing, RegionSalt));
        return Pick(SplitMix64.Unit(BandHash(band, LayerSalt), 1) < warm ? Warm : Pale, band, LayerSalt);
    }

    /// <summary>
    /// Paints the formation band of one column of a chunk (<see cref="ColumnCache.GenerateColumn"/>, after the fill laid
    /// it as bare rock): every rock cell from a few under the band's base up takes <see cref="BlockAt"/>, and an exposed
    /// top within <see cref="DesertRockConfig.SandDrift"/> of the base, standing on the ground, takes sand.
    /// </summary>
    internal static void Paint(ushort[] blocks, int x, int z, int worldX, int worldZ, int lowerBoundY, int bandBase,
        UInt128 solid, BandCover cover)
    {
        var top = FunkyColumns.TopOf(bandBase, solid);
        var from = Math.Max(lowerBoundY, bandBase - DesertRockConfig.LayerBlocks * 2);
        var to = Math.Min(lowerBoundY + Chunk.Size - 1, top);
        for (var y = from; y <= to; y++)
        {
            var index = Chunk.Idx(x, y - lowerBoundY, z);
            if (blocks[index] != TerrainGenerator.RockBlock) continue;
            var drift = y > bandBase && y <= bandBase + DesertRockConfig.SandDrift
                        && FunkyColumns.CoverAbove(bandBase, solid, y) == 0
                        && FunkyColumns.SolidBelow(bandBase, solid, y) == int.MaxValue;
            blocks[index] = drift ? TerrainGenerator.SandBlock : BlockAt(cover, worldX, y, worldZ);
        }
    }

    private static ulong BandHash(int band, int salt) => SplitMix64.Hash(band, salt, WorldGenerationConfig.Seed ^ salt);

    private static ushort Pick((ushort Block, float Weight)[] palette, int band, int salt)
    {
        var total = 0f;
        foreach (var (_, weight) in palette) total += weight;
        var pick = SplitMix64.Unit(BandHash(band, salt), 0) * total;
        foreach (var (block, weight) in palette)
        {
            if (pick < weight) return block;
            pick -= weight;
        }
        return palette[^1].Block;
    }
}
