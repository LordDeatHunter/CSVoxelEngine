using System;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The Dynamic sea shore: which <see cref="ShoreKind"/> a coastal column wears and the blocks that
/// kind lays (<see cref="Materials"/>), plus the low cliffs a <see cref="ShoreKind.Cliff"/> stretch
/// raises into the heightmap (<see cref="WithCliff"/>). The kind is a pure function of (x, z) and the
/// seed: the land biome the coast belongs to (the climate classified with no ocean,
/// <see cref="LandBiomeAt"/>) picks a table of kinds, and a low-frequency shore noise running along
/// the coast picks the entry, so one biome's coast still alternates between beaches, rock and cliffs.
/// Only columns in the shore band (<see cref="InBand"/>) are asked, and only on Dynamic worlds; a
/// Legacy world and every other column keep the old sand shelf.
/// </summary>
internal static class CoastShores
{
    private static FastNoiseLite ShoreNoise;
    private static FastNoiseLite JitterNoise;
    private static FastNoiseLite CliffHeightNoise;

    // Each biome's coast, in shore-noise order: neighbors in the table are neighbors along the coast,
    // so a cliff tapers into rock and a beach into gravel. The second value is where the entry ends.
    private static readonly (ShoreKind Kind, float End)[] TemperateTable =
        [(ShoreKind.Grass, 0.2f), (ShoreKind.Sand, 0.52f), (ShoreKind.Gravel, 0.66f), (ShoreKind.Rocky, 0.78f), (ShoreKind.Cliff, 1f)];
    private static readonly (ShoreKind Kind, float End)[] TaigaTable =
        [(ShoreKind.Sand, 0.18f), (ShoreKind.Gravel, 0.48f), (ShoreKind.Rocky, 0.7f), (ShoreKind.Cliff, 1f)];
    private static readonly (ShoreKind Kind, float End)[] FrozenTable =
        [(ShoreKind.Icy, 0.32f), (ShoreKind.Gravel, 0.55f), (ShoreKind.Rocky, 0.75f), (ShoreKind.Cliff, 1f)];
    private static readonly (ShoreKind Kind, float End)[] SteppeTable =
        [(ShoreKind.Grass, 0.3f), (ShoreKind.Sand, 0.52f), (ShoreKind.Gravel, 0.74f), (ShoreKind.Cliff, 1f)];
    private static readonly (ShoreKind Kind, float End)[] SavannaTable =
        [(ShoreKind.Grass, 0.18f), (ShoreKind.Sand, 0.68f), (ShoreKind.Rocky, 0.84f), (ShoreKind.Cliff, 1f)];
    private static readonly (ShoreKind Kind, float End)[] JungleTable =
        [(ShoreKind.Grass, 0.2f), (ShoreKind.Mud, 0.6f), (ShoreKind.Sand, 1f)];
    private static readonly (ShoreKind Kind, float End)[] DesertTable =
        [(ShoreKind.Sand, 0.7f), (ShoreKind.Rocky, 0.85f), (ShoreKind.Cliff, 1f)];
    private static readonly (ShoreKind Kind, float End)[] CharredTable =
        [(ShoreKind.Rocky, 0.65f), (ShoreKind.Gravel, 1f)];

    private static readonly ushort GrassBlock = ContentRegistry.RequireBlock("grass").Id;
    private static readonly ushort DirtBlock = ContentRegistry.RequireBlock("dirt").Id;
    private static readonly ushort CobbleBlock = ContentRegistry.RequireBlock("cobblestone").Id;
    private static readonly ushort MossyCobbleBlock = ContentRegistry.RequireBlock("mossy_cobblestone").Id;
    private static readonly ushort FrostStoneBlock = ContentRegistry.RequireBlock("frost_stone").Id;
    private static readonly ushort FrostCobbleBlock = ContentRegistry.RequireBlock("cobbled_frost_stone").Id;
    private static readonly ushort SandstoneCobbleBlock = ContentRegistry.RequireBlock("cobbled_sandstone").Id;
    private static readonly ushort CharredCobbleBlock = ContentRegistry.RequireBlock("cobbled_charred_stone").Id;

    static CoastShores() => Reseed();

    /// <summary>Builds the noises from the current seed: once statically, and again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed()
    {
        ShoreNoise = TerrainNoise.MakeNoise(271, CoastConfig.ShoreFrequency, octaves: 2);
        JitterNoise = TerrainNoise.MakeNoise(272, CoastConfig.ShoreJitterFrequency);
        CliffHeightNoise = TerrainNoise.MakeNoise(273, CoastConfig.CliffHeightFrequency);
    }

    /// <summary>Whether a column of this folded ocean weight is a Dynamic shore column.</summary>
    internal static bool InBand(float oceanWeight) =>
        WorldSeed.Profile == WorldGenProfile.Dynamic
        && oceanWeight >= CoastConfig.ShoreWeightStart && oceanWeight <= CoastConfig.ShoreWeightEnd;

    /// <summary>The land biome the coast at (x, z) belongs to: the climate classified as if no sea were there.</summary>
    internal static Biome LandBiomeAt(float x, float z) => BiomeClassifier.WeightsForOcean(x, z, 0f, out _, out _);

    /// <summary>
    /// The shore kind at (x, z) and the cliff strength there (0..1, fading in and out at both ends of a
    /// cliff stretch, 0 off one). <paramref name="land"/> is the coast's land biome (<see cref="LandBiomeAt"/>).
    /// </summary>
    internal static ShoreKind KindAt(float x, float z, Biome land, out float cliff)
    {
        var table = TableFor(land);
        var smooth = ShoreValue(x, z);
        cliff = CliffStrength(table, smooth);
        return Pick(table, Math.Clamp(smooth + CoastConfig.ShoreJitter * JitterNoise.GetNoise(x, z), 0f, 0.9999f));
    }

    /// <summary>The kind <paramref name="value"/> (0..1) picks out of a table.</summary>
    internal static ShoreKind Pick(ReadOnlySpan<(ShoreKind Kind, float End)> table, float value)
    {
        foreach (var (kind, end) in table)
            if (value < end) return kind;
        return table[^1].Kind;
    }

    /// <summary>The kinds a land biome's coast takes, in shore-noise order.</summary>
    internal static ReadOnlySpan<(ShoreKind Kind, float End)> TableFor(Biome land) => land switch
    {
        Biome.Taiga => TaigaTable,
        Biome.Frozen => FrozenTable,
        Biome.Steppe => SteppeTable,
        Biome.Savanna => SavannaTable,
        Biome.Jungle => JungleTable,
        Biome.Desert => DesertTable,
        Biome.Charred => CharredTable,
        _ => TemperateTable,
    };

    // The shore noise spread over 0..1. Two-octave OpenSimplex rarely leaves +-0.7, so it is stretched to
    // give the table's end entries their share
    private static float ShoreValue(float x, float z) =>
        Math.Clamp(0.5f + 0.75f * ShoreNoise.GetNoise(x, z), 0f, 0.9999f);

    // How deep inside the table's cliff entry the smooth shore value lies, eased across CliffFade at both ends
    private static float CliffStrength(ReadOnlySpan<(ShoreKind Kind, float End)> table, float value)
    {
        var start = 0f;
        foreach (var (kind, end) in table)
        {
            if (kind == ShoreKind.Cliff)
                return MathUtils.SmoothStep(start, start + CoastConfig.CliffFade, value)
                       * (1f - MathUtils.SmoothStep(end - CoastConfig.CliffFade, end, end < 1f ? value : 0f));
            start = end;
        }
        return 0f;
    }

    /// <summary>
    /// The column height on a cliff stretch of this <paramref name="strength"/>: the land is held up to the
    /// cliff top until the (ragged) cliff edge and dropped to the cliff foot under the sea past it, so the
    /// coast meets the water in a wall. The top rises in from the land side and never lowers land already
    /// higher; the foot never raises a floor already deeper. Exactly <paramref name="height"/> at strength 0.
    /// </summary>
    internal static int WithCliff(float x, float z, int height, float oceanWeight, float strength)
    {
        if (strength <= 0f) return height;
        var edge = CoastConfig.CliffEdgeWeight + CoastConfig.CliffEdgeJitter * JitterNoise.GetNoise(x * 0.5f, z * 0.5f);
        if (oceanWeight >= edge)
        {
            var foot = WorldGenerationConfig.SeaLevel - CoastConfig.CliffFootDepth;
            return height <= foot ? height : (int)MathF.Round(MathUtils.Lerp(height, foot, strength));
        }

        var top = WorldGenerationConfig.SeaLevel + MathUtils.Lerp(CoastConfig.CliffMinHeight, CoastConfig.CliffMaxHeight,
            0.5f + 0.5f * CliffHeightNoise.GetNoise(x, z));
        if (height >= top) return height;
        var rise = MathUtils.SmoothStep(CoastConfig.CliffRiseStart, edge - CoastConfig.CliffFade, oceanWeight);
        return (int)MathF.Round(MathUtils.Lerp(height, top, rise * strength));
    }

    /// <summary>
    /// The top block, the soil block and the soil depth of an ocean shore column of this kind whose terrain
    /// height is <paramref name="height"/>: the beach material at and under the waterline, the land biome's own
    /// cover on a column standing <see cref="CoastConfig.ShoreDryReach"/> or more above it. Deeper columns
    /// (under the sand shelf) never ask.
    /// </summary>
    internal static void Materials(ShoreKind kind, Biome land, int x, int z, int height,
        out ushort top, out ushort soil, out int soilDepth)
    {
        var sea = WorldGenerationConfig.SeaLevel;
        soilDepth = 2;
        var dry = height > sea + CoastConfig.ShoreDryReach
                  || kind == ShoreKind.Cliff && height > sea + 1
                  || kind is ShoreKind.Grass or ShoreKind.Mud && height > sea + 1;
        if (dry)
        {
            LandCover(land, out top, out soil);
            soilDepth = kind == ShoreKind.Cliff ? 1 : 2;
            return;
        }

        var rock = RockFor(land);
        var roll = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ 0xC0A4), 0);
        switch (kind)
        {
            case ShoreKind.Gravel:
                // Pebbles: a temperate gravel beach keeps a few sand pockets, a cold or volcanic one broken rock
                top = roll >= 0.12f ? TerrainGenerator.GravelBlock
                    : land is Biome.Charred or Biome.Frozen or Biome.Taiga ? CobbleFor(land, height) : TerrainGenerator.SandBlock;
                soil = TerrainGenerator.GravelBlock;
                return;
            case ShoreKind.Rocky:
            case ShoreKind.Cliff:
                top = roll < 0.3f ? CobbleFor(land, height)
                    : roll < 0.42f ? TerrainGenerator.GravelBlock : rock;
                soil = rock;
                return;
            case ShoreKind.Grass:
                // Grass to the waterline, dirt under the water
                top = height >= sea ? GrassBlock : DirtBlock;
                soil = DirtBlock;
                return;
            case ShoreKind.Mud:
                top = height >= sea && roll < 0.4f ? GrassBlock : TerrainGenerator.MudBlock;
                soil = height >= sea ? DirtBlock : TerrainGenerator.MudBlock;
                return;
            case ShoreKind.Icy:
                // Frozen soil on the dry edge (the snow pass lays its snow on it), ice and frost stone at the line
                top = height > sea ? TerrainGenerator.PermafrostBlock
                    : roll < 0.35f ? TerrainGenerator.IceBlock
                    : roll < 0.6f ? FrostCobbleBlock : TerrainGenerator.GravelBlock;
                soil = height > sea ? TerrainGenerator.PermafrostBlock : FrostStoneBlock;
                return;
            default:
                top = TerrainGenerator.SandBlock;
                soil = TerrainGenerator.SandBlock;
                return;
        }
    }

    /// <summary>The land biome's own surface cover: grass over dirt, the desert's sand over sandstone, the
    /// frozen plain's permafrost, the Charred land's dark rock over cinder.</summary>
    internal static void LandCover(Biome land, out ushort top, out ushort soil)
    {
        (top, soil) = land switch
        {
            Biome.Desert => (TerrainGenerator.SandBlock, TerrainGenerator.SandstoneBlock),
            Biome.Frozen => (TerrainGenerator.PermafrostBlock, TerrainGenerator.PermafrostBlock),
            Biome.Charred => (TerrainGenerator.CharredStoneBlock, TerrainGenerator.CinderSoilBlock),
            _ => (GrassBlock, DirtBlock),
        };
    }

    /// <summary>The bedrock a land biome's coast shows: frost stone in the cold, sandstone by the desert,
    /// charred stone by the volcanic province, plain stone elsewhere.</summary>
    internal static ushort RockFor(Biome land) => land switch
    {
        Biome.Frozen or Biome.Taiga => FrostStoneBlock,
        Biome.Desert => TerrainGenerator.SandstoneBlock,
        Biome.Charred => TerrainGenerator.CharredStoneBlock,
        _ => TerrainGenerator.RockBlock,
    };

    /// <summary>The broken rock of <see cref="RockFor"/>; a wet temperate cobble at the waterline is mossy.</summary>
    internal static ushort CobbleFor(Biome land, int y) => land switch
    {
        Biome.Frozen or Biome.Taiga => FrostCobbleBlock,
        Biome.Desert => SandstoneCobbleBlock,
        Biome.Charred => CharredCobbleBlock,
        _ => y <= WorldGenerationConfig.SeaLevel + 1 ? MossyCobbleBlock : CobbleBlock,
    };
}
