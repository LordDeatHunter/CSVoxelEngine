using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// Where the sky's meadow is wood and where open plain, and which tree stands there: a noise (seed offset 241) that eases
/// from one to the other, leaning to woods on the biggest land, and a second, broader one (242) that parts the sky oak's
/// woods from the windcedar's. The trees (<see cref="SkyStands"/>) and the undergrowth (<see cref="SkyCover"/>) read the
/// same field, so the ferns lie under the trees. A pure function of (x, z) and the seed.
/// </summary>
internal static class SkyWoods
{
    private static FastNoiseLite _woods = null!, _cedar = null!;
    private static readonly TreeSpecies Windcedar = TreeSpeciesRegistry.Require("windcedar");

    static SkyWoods() => Reseed();

    /// <summary>Builds the noises from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _woods = TerrainGenerator.MakeNoise(241, SkyGroundConfig.WoodsFrequency, octaves: 2);
        _cedar = TerrainGenerator.MakeNoise(242, SkyGroundConfig.CedarFrequency);
    }

    /// <summary>Whether <paramref name="island"/> is of the smallest tier: plainer than the others, a few trees all over it
    /// and no woods.</summary>
    internal static bool IsSmall(in SkyIsland island) => island.Plan is { Tier: SkyIslandBodyConfig.Tiers - 1 };

    /// <summary>How wooded column (x, z) of <paramref name="island"/> is: 0 open plain, 1 deep wood.</summary>
    internal static float At(in SkyIsland island, int x, int z)
    {
        if (IsSmall(island)) return 0f;
        // A lake's shore and an orchard's edge are lush all round
        var lean = island.IsLandmass || island.Plan is { Tier: 0 } || island.HasLake ? SkyGroundConfig.BigIslandWoods : 0f;
        return MathUtils.SmoothStep(SkyGroundConfig.WoodsFrom, SkyGroundConfig.WoodsTo, _woods.GetNoise(x, z) + lean);
    }

    /// <summary>The tree a root spot at (x, z) of <paramref name="island"/> would take there, picked by the 0..1
    /// <paramref name="roll"/>, and the chance that it does.</summary>
    internal static (TreeSpecies? Tree, float Chance) TreeAt(in SkyIsland island, SkyIslandPalette palette, SkyBiome biome,
        int x, int z, float roll)
    {
        if (biome == SkyBiome.BalancingStones) return (palette.Tree, SkyGroundConfig.DwarfPineChance);
        if (SkyOrchards.IsOrchard(island)) return (palette.Tree, palette.TreeChance / 2f);
        var woods = At(island, x, z);
        if (biome == SkyBiome.FrostHighland)
            return (palette.Tree, MathUtils.Lerp(SkyGroundConfig.FrostOpenTreeChance, SkyGroundConfig.FrostThicketTreeChance, woods));

        var cedar = MathUtils.Lerp(SkyGroundConfig.CedarMinShare, SkyGroundConfig.CedarMaxShare,
            MathUtils.SmoothStep(-0.25f, 0.35f, _cedar.GetNoise(x, z)));
        var chance = IsSmall(island)
            ? SkyGroundConfig.SmallIslandTreeChance
            : MathUtils.Lerp(SkyGroundConfig.PlainTreeChance, SkyGroundConfig.WoodsTreeChance, woods);
        return (roll < cedar ? Windcedar : palette.Tree, chance);
    }
}
