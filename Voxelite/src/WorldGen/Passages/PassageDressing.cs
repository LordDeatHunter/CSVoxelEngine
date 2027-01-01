using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>
/// Dresses the mountain passages (<see cref="PassageCells"/>): turf on the way as far in as the daylight reaches, thinning
/// into gravel, earth and mossy stone toward the middle, grass and ferns on it, a few glowing mushrooms in the dark of a
/// long one; rubble along the walls; and the walls, the roof and the sides of the cuttings in upright columns of stone and
/// cobble. Cold land has permafrost and frost stone in its place. On walls and roof only plain rock is dressed, so an ore keeps
/// its cell; the ground of the way is laid whole.
/// </summary>
internal static class PassageDressing
{
    private static readonly ushort Turf = TerrainGenerator.SurfaceBlock;
    private static readonly ushort Soil = TerrainGenerator.SoilBlock;
    private static readonly ushort Stone = TerrainGenerator.RockBlock;
    private static readonly ushort Gravel = TerrainGenerator.GravelBlock;
    private static readonly ushort Permafrost = TerrainGenerator.PermafrostBlock;
    private static readonly ushort Cobble = ContentRegistry.RequireBlock("cobblestone").Id;
    private static readonly ushort MossyCobble = ContentRegistry.RequireBlock("mossy_cobblestone").Id;
    private static readonly ushort FrostStone = ContentRegistry.RequireBlock("frost_stone").Id;
    private static readonly ushort FrostCobble = ContentRegistry.RequireBlock("cobbled_frost_stone").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort TallGrass = ContentRegistry.RequireBlock("tall_grass").Id;
    private static readonly ushort GlowMushroom = ContentRegistry.RequireBlock("glow_mushroom").Id;

    // Rows of soil under the turf, of rock dressed over the opening, and of one stretch of a broken column
    private const int SoilRows = 2;
    private const int RoofRows = 3;
    private const int StretchRows = 9;

    /// <summary>Every row <see cref="Stamp"/> can write.</summary>
    internal static StampBand WriteBand(PassageCells cells) => new(cells.Lowest - StretchRows, cells.Highest + 1);

    internal static void Stamp(ushort[] blocks, ColumnData column, PassageCells cells, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var cell = cells[i];
            if (cell.Part == PassagePart.None || cell.Cover == PassageCover.Buried) continue;
            var (worldX, worldZ) = (worldX0 + x, worldZ0 + z);
            var cold = column.Biomes[i] == Biome.Frozen;
            var floor = cell.Floor - worldY0;
            // The rock: a wall, a mouth's face and a cutting's side all the way up, a roof a few rows over the opening
            var from = cell.Part switch
            {
                PassagePart.Wall => floor,
                PassagePart.Open => floor - StretchRows,
                _ => cell.Top + 1 - worldY0,
            };
            var to = cell.Part == PassagePart.Open ? floor
                : cell.Part == PassagePart.Wall || cell.Inside < PassageConfig.LipRelief + 1f
                    ? column.Heights[i] - PassageConfig.MinRoof / 2 - worldY0
                    : cell.Top + RoofRows - worldY0;
            if (cell.Cover == PassageCover.Broken || cell.Part == PassagePart.Roofed)
                for (var y = Math.Max(from, 0); y <= Math.Min(to, Chunk.SizeMask); y++)
                {
                    ref var here = ref blocks[Chunk.Idx(x, y, z)];
                    if (here == Stone || cell.Part == PassagePart.Open && (here == Turf || here == Soil))
                        here = RockAt(cell, worldY0 + y, cold);
                }
            if (cell.Part == PassagePart.Wall) continue;
            StampFloor(blocks, cell, x, floor, z, worldX, worldZ, cold);
        }
    }

    // The ground of the way, its rubble and what grows there
    private static void StampFloor(ushort[] blocks, in PassageCell cell, int x, int floor, int z, int worldX, int worldZ, bool cold)
    {
        if (floor + 1 < 0 || floor - SoilRows >= Chunk.Size) return;
        var hash = SplitMix64.Hash(worldX, worldZ, WorldGenerationConfig.Seed ^ PassageConfig.Salt);
        var rubble = cell.Cover == PassageCover.Broken;
        // A ledge of a cutting's side or a bank of rubble catches some turf; the way is all turf as far as the light goes
        var lit = 1f - MathUtils.SmoothStep(PassageConfig.TurfFull, PassageConfig.TurfEnd, cell.Inside);
        var patch = 0.8f * ValueLattice.Sample(worldX, 0f, worldZ, 5f, PassageConfig.Salt) + 0.2f * SplitMix64.Unit(hash, 1);
        var turf = rubble ? SplitMix64.Unit(cell.Rock, 7) < 0.4f * lit : lit >= 1f || patch < lit;
        var ground = turf ? cold ? Permafrost : Turf
            : rubble ? RockAt(cell, cell.Floor, cold)
            : BareAt(patch - lit, cold);
        for (var y = Math.Max(floor - SoilRows, 0); y <= Math.Min(floor, Chunk.SizeMask); y++)
        {
            ref var here = ref blocks[Chunk.Idx(x, y, z)];
            if (!BlockType.IsSolid(here) || rubble && !turf && y < floor) continue;
            here = y == floor ? ground : cold ? Permafrost : Soil;
        }

        // Out under the sky the ordinary ground cover grows on the turf
        if (cell.Part != PassagePart.Roofed || (uint)(floor + 1) >= Chunk.Size) return;
        ref var over = ref blocks[Chunk.Idx(x, floor + 1, z)];
        if (over != BlockType.Air) return;
        var roll = SplitMix64.Unit(hash, 2);
        if (turf && !cold && roll < PassageConfig.PlantShare * (0.35f + 0.65f * lit) * (rubble ? 0.5f : 1f))
            over = SplitMix64.Unit(hash, 3) < 0.25f + 0.5f * (1f - lit) ? Fern : TallGrass;
        else if (cell.Inside > PassageConfig.GlowInside && roll > 1f - PassageConfig.GlowShare)
            over = GlowMushroom;
    }

    // The bare ground between the last turf: earth at its edge, then gravel and mossy stone
    private static ushort BareAt(float past, bool cold) =>
        cold ? past < 0.3f ? Gravel : FrostCobble
        : past < 0.12f ? Soil
        : past < 0.38f ? Gravel
        : past < 0.55f ? MossyCobble
        : Stone;

    // One upright column of broken rock changes its stone every so many rows
    private static ushort RockAt(in PassageCell cell, int y, bool cold)
    {
        var shift = (int)(SplitMix64.Unit(cell.Rock, 8) * StretchRows);
        var roll = SplitMix64.Unit(SplitMix64.Mix(cell.Rock ^ (ulong)(uint)((y + shift) / StretchRows)), 0);
        if (cold) return roll < 0.55f ? Stone : roll < 0.8f ? FrostStone : FrostCobble;
        // Moss keeps to the damp foot of the walls
        var damp = y - cell.Floor < 6 ? 0.22f : 0.05f;
        return roll < damp ? MossyCobble : roll < damp + 0.27f ? Cobble : Stone;
    }
}
