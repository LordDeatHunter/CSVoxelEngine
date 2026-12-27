using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// Dresses the trails' floors (<see cref="TrailRows"/>) in uneven patches of the biome's own loose stone: cobble, mossy
/// cobble, gravel, bare rock and a little grass in temperate land, frost stone and gravel in the cold, sandstone and gravel
/// in dry land, and nothing green high up. The patches thin out over a trail's edges, and its broken rim is cobble. Replaces
/// only the rock and soil a trail was cut from, so an ore, a cave mouth or water keeps its cell.
/// </summary>
internal static class TrailPaving
{
    private static readonly ushort Gravel = TerrainGenerator.GravelBlock;
    private static readonly ushort Stone = TerrainGenerator.RockBlock;
    private static readonly ushort Cobble = ContentRegistry.RequireBlock("cobblestone").Id;
    private static readonly ushort MossyCobble = ContentRegistry.RequireBlock("mossy_cobblestone").Id;
    private static readonly ushort FrostStone = ContentRegistry.RequireBlock("frost_stone").Id;
    private static readonly ushort FrostCobble = ContentRegistry.RequireBlock("cobbled_frost_stone").Id;
    private static readonly ushort Permafrost = ContentRegistry.RequireBlock("permafrost").Id;
    private static readonly ushort RedCobble = ContentRegistry.RequireBlock("cobbled_red_sandstone").Id;
    private static readonly ushort OchreClay = ContentRegistry.RequireBlock("ochre_clay").Id;
    private static readonly ushort Grass = TerrainGenerator.SurfaceBlock;

    // From the bottom of the patch noise to its top; a block named twice covers more ground
    private static readonly ushort[] Temperate =
        [Grass, Grass, MossyCobble, Cobble, Cobble, Stone, Gravel, Gravel, Cobble, MossyCobble, Grass];
    private static readonly ushort[] High = [Gravel, Gravel, Stone, Cobble, Cobble, Cobble, Stone, Gravel, Gravel, Cobble];
    private static readonly ushort[] Cold =
        [Permafrost, FrostCobble, FrostCobble, FrostStone, Gravel, Gravel, FrostCobble, Cobble, Gravel, FrostCobble];
    private static readonly ushort[] Dry =
        [Grass, Gravel, Gravel, Cobble, OchreClay, Stone, Cobble, Cobble, Gravel, RedCobble, Gravel, Grass];

    /// <summary>Every row <see cref="Stamp"/> can write.</summary>
    internal static StampBand WriteBand(TrailRows trails) => new(trails.Lowest, trails.Highest);

    internal static void Stamp(ushort[] blocks, ColumnData column, TrailRows trails, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var floor = trails.FloorAt(i, out var row);
            if (floor is TrailFloor.None or TrailFloor.Wall || (uint)(row - worldY0) >= Chunk.Size) continue;
            var cell = Chunk.Idx(x, row - worldY0, z);
            var here = blocks[cell];
            if (here == BlockType.Air || BlockType.IsFluid(here) || !BlockType.IsSolid(here)) continue;
            var (worldX, worldZ) = (worldX0 + x, worldZ0 + z);
            var hash = SplitMix64.Hash(worldX, worldZ, WorldGenerationConfig.Seed ^ TrailRangeConfig.GreatSalt);
            var biome = column.Biomes[i];
            if (floor == TrailFloor.Rim)
            {
                blocks[cell] = biome is Biome.Frozen or Biome.Taiga ? FrostCobble
                    : row < TrailRangeConfig.BareTrailHeight && SplitMix64.Unit(hash, 3) < 0.4f ? MossyCobble : Cobble;
                continue;
            }
            if (floor == TrailFloor.Fringe && SplitMix64.Unit(hash, 2) < 0.6f) continue;
            blocks[cell] = PatchAt(PaletteOf(biome, row), worldX, worldZ, hash);
        }
    }

    private static ushort[] PaletteOf(Biome biome, int row) =>
        biome is Biome.Frozen or Biome.Taiga ? Cold
        : row >= TrailRangeConfig.BareTrailHeight ? High
        : TerrainStrata.IsArid(biome) ? Dry
        : Temperate;

    // Patches a few blocks across, frayed cell by cell
    private static ushort PatchAt(ushort[] palette, int x, int z, ulong hash)
    {
        var patch = 0.5f + 0.62f * TrailShape.PatchNoise(x, z) + 0.14f * (SplitMix64.Unit(hash, 1) - 0.5f);
        return palette[Math.Clamp((int)(patch * palette.Length), 0, palette.Length - 1)];
    }
}
