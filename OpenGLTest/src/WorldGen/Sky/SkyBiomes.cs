using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// Which <see cref="SkyBiome"/> the sky holds where (<c>L-13</c>), and what each biome
/// builds its islands of. The biome is <see cref="SkyBiomeField.At"/>: a coherent low-frequency 2D noise cut at
/// <see cref="SkyIslandConfig.SkyFrostMinValue"/>, meadow below, frost highland above. An island
/// takes the biome at its center (<see cref="OfIsland"/>), so the whole island wears one palette and its
/// neighbors in a zone mostly share it. A pure function of (x, z), the seed and the profile.
/// <para>
/// A Dynamic world builds every island of the sky's own ground in both biomes: <c>sky_grass</c> over <c>skysoil</c>
/// over <c>skystone</c>, the grass tinted from green to ice blue by <see cref="SkyBiomeField.FrostWeight"/>, so only
/// the flora tells the biomes apart, and a landmass's columns in the band where the weight eases pick the frost flora
/// by a hash under it (<see cref="OfColumn"/>), so the crystals, ferns and crystal trees thin out across it. A Legacy
/// world keeps the pre-change palettes (grass, dirt and stone; frosted turf, permafrost and frost stone) and the hard
/// cut, byte for byte.
/// </para>
/// </summary>
public static class SkyBiomes
{
    // Salt of the hash a landmass column in the blend band compares with its frost weight
    private const ulong FrostDitherSalt = 0x534B4644UL;

    private static readonly SkyIslandPalette[] LegacyPalettes;
    private static readonly SkyIslandPalette LegacyLakePalette;
    private static readonly SkyIslandPalette LegacyOrchardPalette;
    private static readonly SkyIslandPalette[] SkyGroundPalettes;
    private static readonly SkyIslandPalette SkyGroundLakePalette;
    private static readonly SkyIslandPalette SkyGroundOrchardPalette;

    static SkyBiomes()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        LegacyPalettes = new SkyIslandPalette[Enum.GetValues<SkyBiome>().Length];
        LegacyPalettes[(int)SkyBiome.Meadow] = new SkyIslandPalette(
            Top: TerrainGenerator.SurfaceBlock, Soil: TerrainGenerator.SoilBlock, Core: TerrainGenerator.RockBlock,
            SoilDepth: SkyIslandConfig.IslandSoilDepth, Sparkle: BlockType.Air, SparkleRate: 1,
            // Tall grass twice as often as a flower
            Plants: [Block("tall_grass"), Block("tall_grass"), Block("flower")], PlantRate: SkyIslandConfig.MeadowPlantRate,
            VineRate: SkyIslandConfig.MeadowVineRate,
            Tree: TreeSpeciesRegistry.Require("sky_oak"), TreeChance: SkyIslandConfig.MeadowTreeChance);
        LegacyPalettes[(int)SkyBiome.FrostHighland] = new SkyIslandPalette(
            Top: Block("frost_grass"), Soil: Block("permafrost"), Core: Block("frost_stone"),
            SoilDepth: SkyIslandConfig.IslandSoilDepth, Sparkle: Block("crystal_block"), SparkleRate: SkyIslandConfig.FrostCrystalRate,
            Plants: [Block("frost_fern")], PlantRate: SkyIslandConfig.FrostPlantRate,
            VineRate: SkyIslandConfig.FrostVineRate,
            Tree: TreeSpeciesRegistry.Require("crystal_tree"), TreeChance: SkyIslandConfig.FrostTreeChance);
        // A lake island is always a meadow, whatever the sky's climate there, its rim lusher: flowers and bushes among the
        // tall grass, a tree in nearly every cell
        var meadow = LegacyPalettes[(int)SkyBiome.Meadow];
        LegacyLakePalette = meadow with
        {
            Plants = [Block("tall_grass"), Block("flower"), Block("flower"), Block("bush")], PlantRate = SkyIslandConfig.LakePlantRate,
            TreeChance = SkyIslandConfig.LakeTreeChance,
        };
        LegacyOrchardPalette = meadow with
        {
            Plants = [Block("flower"), Block("flower"), Block("tall_grass")], PlantRate = SkyIslandConfig.OrchardPlantRate,
            Tree = TreeSpeciesRegistry.Require("apple_tree"), TreeChance = SkyIslandConfig.OrchardTreeChance,
        };

        // The same palettes on the sky's own ground, their tall grass the sky-tinted one
        var tallGrass = Block("tall_grass");
        var skyTallGrass = Block("sky_tall_grass");
        var skyGrass = Block("sky_grass");
        var skysoil = Block("skysoil");
        var skystone = Block("skystone");
        SkyIslandPalette OnSkyGround(SkyIslandPalette palette) => palette with
        {
            Top = skyGrass, Soil = skysoil, Core = skystone,
            Plants = Array.ConvertAll(palette.Plants, plant => plant == tallGrass ? skyTallGrass : plant),
        };
        SkyGroundPalettes = Array.ConvertAll(LegacyPalettes, OnSkyGround);
        SkyGroundLakePalette = OnSkyGround(LegacyLakePalette);
        SkyGroundOrchardPalette = OnSkyGround(LegacyOrchardPalette);
    }

    /// <summary>Whether this world's islands are built of the sky's own ground: Dynamic worlds only.</summary>
    public static bool OnSkyGround => WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The sky biome at column (x, z).</summary>
    public static SkyBiome At(float x, float z) => SkyBiomeField.At(x, z);

    /// <summary>The biome <paramref name="island"/> wears: the one at its center.</summary>
    public static SkyBiome OfIsland(in SkyIsland island) => At(island.CenterX, island.CenterZ);

    /// <summary>The biome of column (x, z) of <paramref name="island"/>: an ordinary island wears its center's biome
    /// whole, a landmass changes biome across its length with the noise. On the sky's own ground a landmass column
    /// where the frost weight eases is frost highland where a column hash falls under the weight, so its flora thins
    /// out across the band; the weight is exactly 0 or 1 outside it, where this is the plain cut.</summary>
    public static SkyBiome OfColumn(in SkyIsland island, float x, float z)
    {
        if (!island.IsLandmass) return At(island.CenterX, island.CenterZ);
        if (!OnSkyGround) return At(x, z);
        var roll = (Hash((int)MathF.Floor(x), (int)MathF.Floor(z), FrostDitherSalt) >> 40) / (float)(1UL << 24);
        return roll < SkyBiomeField.FrostWeight(x, z) ? SkyBiome.FrostHighland : SkyBiome.Meadow;
    }

    /// <summary>The palette of <paramref name="biome"/> in this world.</summary>
    public static SkyIslandPalette Palette(SkyBiome biome) => (OnSkyGround ? SkyGroundPalettes : LegacyPalettes)[(int)biome];

    /// <summary>The palette column (x, z) of <paramref name="island"/> is built of: a lake island's lush meadow, an
    /// orchard's (<see cref="SkyOrchards"/>), else its biome's (<see cref="OfColumn"/>). The one lookup the island stamp,
    /// its trees and the far LOD share.</summary>
    public static SkyIslandPalette PaletteOfColumn(in SkyIsland island, float x, float z)
    {
        if (island.Shape == SkyIslandShape.Lake) return OnSkyGround ? SkyGroundLakePalette : LegacyLakePalette;
        if (SkyOrchards.IsOrchard(island)) return OnSkyGround ? SkyGroundOrchardPalette : LegacyOrchardPalette;
        return Palette(OfColumn(island, x, z));
    }

    /// <summary>A hash of column (x, z), <paramref name="salt"/> and the seed: each salt picks its own
    /// scatter, so two features hashing one column never line up.</summary>
    public static ulong Hash(int x, int z, ulong salt)
    {
        var packed = ((ulong)(uint)x * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)z * 0x165667B19E3779F9UL);
        return SplitMix64.Mix(packed ^ SplitMix64.Mix((ulong)(uint)WorldGenerationConfig.Seed ^ salt));
    }
}
