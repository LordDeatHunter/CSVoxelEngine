using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky.Islands;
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
/// by a hash under it (<see cref="OfColumn"/>), so the crystals, ferns and crystal trees thin out across it. A third
/// biome, the balancing stones, lies over both where its own noise is high. What grows on the ground is
/// <see cref="Ground.SkyCover"/>'s rule there, the palettes only its blocks. A Legacy
/// world keeps the pre-change palettes (grass, dirt and stone; frosted turf, permafrost and frost stone) and the hard
/// cut, byte for byte.
/// </para>
/// </summary>
public static class SkyBiomes
{
    // Salt of the hash a landmass column in the blend band compares with its frost weight
    private const ulong FrostDitherSalt = 0x534B4644UL;
    private const ulong StonesDitherSalt = 0x534B5344UL;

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
            Plants: [Block("tall_grass"), Block("tall_grass"), Block("rose")], PlantRate: SkyIslandConfig.MeadowPlantRate,
            VineRate: SkyIslandConfig.MeadowVineRate,
            Tree: TreeSpeciesRegistry.Require("sky_oak"), TreeChance: SkyIslandConfig.MeadowTreeChance);
        LegacyPalettes[(int)SkyBiome.FrostHighland] = new SkyIslandPalette(
            Top: Block("frost_grass"), Soil: Block("permafrost"), Core: Block("frost_stone"),
            SoilDepth: SkyIslandConfig.IslandSoilDepth, Sparkle: Block("sapphire_crystal"), SparkleRate: SkyIslandConfig.FrostCrystalRate,
            Plants: [Block("frost_fern")], PlantRate: SkyIslandConfig.FrostPlantRate,
            VineRate: SkyIslandConfig.FrostVineRate,
            Tree: TreeSpeciesRegistry.Require("crystal_tree"), TreeChance: SkyIslandConfig.FrostTreeChance);
        // A Legacy world has no balancing stones; its table only has to be as long as the enum
        LegacyPalettes[(int)SkyBiome.BalancingStones] = LegacyPalettes[(int)SkyBiome.Meadow];
        // A lake island is always a meadow, whatever the sky's climate there, its rim lusher: flowers and bushes among the
        // tall grass, a tree in nearly every cell
        var meadow = LegacyPalettes[(int)SkyBiome.Meadow];
        LegacyLakePalette = meadow with
        {
            Plants = [Block("tall_grass"), Block("rose"), Block("rose"), Block("bush")], PlantRate = SkyIslandConfig.LakePlantRate,
            TreeChance = SkyIslandConfig.LakeTreeChance,
        };
        LegacyOrchardPalette = meadow with
        {
            Plants = [Block("rose"), Block("rose"), Block("tall_grass")], PlantRate = SkyIslandConfig.OrchardPlantRate,
            Tree = TreeSpeciesRegistry.Require("apple_tree"), TreeChance = SkyIslandConfig.OrchardTreeChance,
        };

        // The same palettes on the sky's own ground
        var skyGrass = Block("sky_grass");
        var skysoil = Block("skysoil");
        var skystone = Block("skystone");
        SkyIslandPalette OnSkyGround(SkyIslandPalette palette) => palette with
        {
            Top = skyGrass, Soil = skysoil, Core = skystone, SoilDepth = SkyGroundConfig.SoilDepth,
        };
        SkyGroundPalettes = Array.ConvertAll(LegacyPalettes, OnSkyGround);
        SkyGroundPalettes[(int)SkyBiome.FrostHighland] = SkyGroundPalettes[(int)SkyBiome.FrostHighland] with
        {
            SparkleRate = SkyGroundConfig.FrostCrystalRate, PlantRate = SkyGroundConfig.FrostPlantRate,
            Plants = [Block("frost_fern"), Block("tall_grass"), Block("tall_grass")],
        };
        SkyGroundPalettes[(int)SkyBiome.BalancingStones] = SkyGroundPalettes[(int)SkyBiome.Meadow] with
        {
            Top = Block("pale_gravel"), Soil = Block("pale_gravel"), Tree = TreeSpeciesRegistry.Require("dwarf_pine"),
        };
        SkyGroundLakePalette = OnSkyGround(LegacyLakePalette);
        SkyGroundOrchardPalette = OnSkyGround(LegacyOrchardPalette);
    }

    /// <summary>Whether this world's islands are built of the sky's own ground: Dynamic worlds only.</summary>
    public static bool OnSkyGround => WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The sky biome at column (x, z).</summary>
    public static SkyBiome At(float x, float z) =>
        OnSkyGround && SkyBiomeField.StonesWeight(x, z) >= 0.5f ? SkyBiome.BalancingStones : SkyBiomeField.At(x, z);

    /// <summary>The biome an organic island takes as it is built: its middle's, but an island that rolled a lake or an orchard
    /// stays a meadow or a frost highland among the balancing stones too, so neither is lost to them.</summary>
    internal static SkyBiome OfPlan(SkyIslandPlan plan) => plan.Rolled == SkyIslandFeature.None
        ? At(plan.X + 0.5f, plan.Z + 0.5f)
        : SkyBiomeField.At(plan.X + 0.5f, plan.Z + 0.5f);

    /// <summary>The biome <paramref name="island"/> wears: the one at its center.</summary>
    public static SkyBiome OfIsland(in SkyIsland island) => island.Plan?.Body.Biome ?? At(island.CenterX, island.CenterZ);

    /// <summary>The biome of column (x, z) of <paramref name="island"/>: an ordinary island wears its center's biome
    /// whole, a landmass changes biome across its length with the noise. On the sky's own ground a landmass column
    /// where the frost weight eases is frost highland where a column hash falls under the weight, so its flora thins
    /// out across the band; the weight is exactly 0 or 1 outside it, where this is the plain cut. The balancing stones start
    /// in a narrow band of their own, and never on a landmass with a Lost Garden.</summary>
    public static SkyBiome OfColumn(in SkyIsland island, float x, float z)
    {
        if (!island.IsLandmass) return OfIsland(island);
        if (!OnSkyGround) return At(x, z);
        int column = (int)MathF.Floor(x), row = (int)MathF.Floor(z);
        var stones = SkyBiomeField.StonesWeight(x, z);
        if (stones > 0f && Roll(column, row, StonesDitherSalt) < stones && !GardenPlacement.TryOnLandmass(island, out _))
            return SkyBiome.BalancingStones;
        return Roll(column, row, FrostDitherSalt) < SkyBiomeField.FrostWeight(x, z) ? SkyBiome.FrostHighland : SkyBiome.Meadow;
    }

    private static float Roll(int x, int z, ulong salt) => (Hash(x, z, salt) >> 40) / (float)(1UL << 24);

    /// <summary>The palette of <paramref name="biome"/> in this world.</summary>
    public static SkyIslandPalette Palette(SkyBiome biome) => (OnSkyGround ? SkyGroundPalettes : LegacyPalettes)[(int)biome];

    /// <summary>The palette column (x, z) of <paramref name="island"/> is built of: a lake island's lush meadow, an
    /// orchard's (<see cref="SkyOrchards"/>), else its biome's (<see cref="OfColumn"/>). The one lookup the island stamp,
    /// its trees and the far LOD share.</summary>
    public static SkyIslandPalette PaletteOfColumn(in SkyIsland island, float x, float z)
    {
        if (island.HasLake) return OnSkyGround ? SkyGroundLakePalette : LegacyLakePalette;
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
