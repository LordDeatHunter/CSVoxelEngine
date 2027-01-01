using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Sky.Caves;
using VoxelEngine.WorldGen.Sky.Wonders;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// The one rule of what a column of a Dynamic world's island is dressed in (<see cref="SkyDress"/>), from the column, its
/// slope and the seed alone. Level ground is turf over a little soil; toward a drop the soil thins out until the turf hangs
/// over bare rock, and a column in the middle of a steep slope is rock altogether. The meadow's undergrowth follows
/// <see cref="SkyWoods"/>: ferns, bushes and grass under the trees, a sea of grass with clumps of mixed flowers in the
/// open. The plants are the surface's own, which take the color of the turf under them. The frost highland keeps its ferns
/// and a rare sapphire outcrop, the balancing stones their gravel (<see cref="SkyGravel"/>). The sky's wild harvest
/// (<see cref="SkyHarvest"/>) comes before the other plants, and its pods hang where no vine does.
/// </summary>
internal static class SkyCover
{
    private const ulong PlantSalt = 0x534B4344UL, KindSalt = 0x534B434BUL, RockSalt = 0x534B4352UL, PadSalt = 0x534B434CUL;

    private static readonly ushort Grass = ContentRegistry.RequireBlock("tall_grass").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort TallFern = ContentRegistry.RequireBlock("tall_fern").Id;
    private static readonly ushort TallFernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;
    private static readonly ushort Bush = ContentRegistry.RequireBlock("bush").Id;
    private static readonly ushort Sunflower = ContentRegistry.RequireBlock("sunflower").Id;
    private static readonly ushort SunflowerTop = ContentRegistry.RequireBlock("sunflower_top").Id;
    private static readonly ushort LilyPad = ContentRegistry.RequireBlock("lily_pad").Id;

    // A wood's floor: the surface forest's own row of grass, ferns, tall ferns and bushes
    private static readonly ushort[] WoodsPlants = [Grass, Fern, TallFern, Bush];
    private static readonly float[] WoodsWeights = [0.40f, 0.28f, 0.20f, 0.12f];

    private static FastNoiseLite _grass = null!;

    static SkyCover() => Reseed();

    /// <summary>Builds the plains' grass noise from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() => _grass = TerrainGenerator.MakeNoise(244, GroundCoverConfig.MeadowGrassFrequency);

    /// <summary>The dress of column (x, z) of <paramref name="island"/>, whose land tops out at <paramref name="top"/> with
    /// water up to <paramref name="water"/> over it.</summary>
    internal static SkyDress Of(in SkyIsland island, int x, int z, int top, int water, SkySlope slope)
    {
        var biome = SkyBiomes.OfColumn(island, x, z);
        var palette = SkyBiomes.PaletteOfColumn(island, x, z);
        var dress = new SkyDress(palette.Top, palette.Soil, SoilUnder(slope), palette.Core, Vine: SkyFlora.VineLength(palette, x, z),
            Hung: SkyHarvest.HangsPod(x, z) ? SkyHarvest.LanternPod : BlockType.Air);
        if (island.Plan?.Body.Caves is { } caves && caves.IsFloor(x, z, top)) return SkyCaveFloor.Dress(caves, biome, x, z, top, water, dress);
        if (water > top)
        {
            // No pad lies on water that runs
            var afloat = biome != SkyBiome.FrostHighland && island.Plan?.Body.Spill == null && SkyBiomes.Hash(x, z, PadSalt) % SkyGroundConfig.LilyPadRate == 0;
            return dress with { Top = palette.Soil, SoilDepth = 1, Afloat = afloat ? LilyPad : BlockType.Air };
        }

        if (island.Plan?.Body.Room is { } room && room.IsFloor(x, z, top)) return HollowFloor.Dress(biome, x, z, dress);
        if (biome == SkyBiome.BalancingStones && !SkyGravel.TryDress(island, x, z, top, slope, ref dress)) return dress;
        if (IsBareRock(x, z, slope)) return dress with { Top = palette.Core, SoilDepth = 0 };
        if (biome == SkyBiome.FrostHighland)
        {
            return SkyFlora.IsSparkle(palette, x, z)
                ? dress with { Top = palette.Sparkle }
                : dress with { Plant = SkyHarvest.PlantAt(x, z) is not BlockType.Air and var wild ? wild : SkyFlora.PlantAt(palette, x, z) };
        }

        var plant = PlantAt(island, x, z);
        var upper = plant == TallFern ? TallFernTop : plant == Sunflower ? SunflowerTop : BlockType.Air;
        return dress with { Plant = plant, PlantTop = upper };
    }

    // Two cells of soil on level ground, one at a step, none where the flank under the turf would show it
    private static int SoilUnder(SkySlope slope) => slope.Drop >= SkyGroundConfig.RockDrop ? 0
        : slope.Drop == SkyGroundConfig.RockDrop - 1 ? 1 : SkyGroundConfig.SoilDepth;

    /// <summary>Whether a slope is too steep for turf: land drops away on one side and rises on another. Half of the columns
    /// just steep enough keep theirs, so the rock starts in patches.</summary>
    internal static bool IsBareRock(int x, int z, SkySlope slope)
    {
        if (slope.Drop < SkyGroundConfig.RockDrop - 1 || slope.Rise < SkyGroundConfig.RockRise) return false;
        return slope.Drop + slope.Rise > SkyGroundConfig.RockDrop + SkyGroundConfig.RockRise
               || (SkyBiomes.Hash(x, z, RockSalt) & 1) == 0;
    }

    // The meadow's plant over the turf of column (x, z), or air
    private static ushort PlantAt(in SkyIsland island, int x, int z)
    {
        if (SkyHarvest.PlantAt(x, z) is not BlockType.Air and var wild) return wild;
        var hash = SkyBiomes.Hash(x, z, PlantSalt);
        var roll = SplitMix64.Unit(hash, 0);
        var kind = SkyBiomes.Hash(x, z, KindSalt);
        var woods = SkyWoods.At(island, x, z);
        if (SplitMix64.Unit(hash, 1) < woods)
        {
            return roll < SkyGroundConfig.WoodsCover
                ? WoodsPlants[DynamicGroundCover.WeightedPick(SplitMix64.Unit(kind, 0), WoodsWeights)]
                : BlockType.Air;
        }

        var flowers = MeadowFlowers.ClumpShareAt(x, z);
        if (roll < flowers) return MixedFlowerAt(x, z, kind);
        roll = SplitMix64.Unit(hash, 2);
        if (roll < SkyGroundConfig.PlainBushShare) return Bush;
        if (roll < SkyGroundConfig.PlainBushShare + SkyGroundConfig.PlainFernShare) return Fern;
        var field = MathUtils.SmoothStep(GroundCoverConfig.MeadowGrassThinAt, GroundCoverConfig.MeadowGrassThickAt, _grass.GetNoise(x, z));
        return SplitMix64.Unit(hash, 3) < MathUtils.Lerp(SkyGroundConfig.PlainGrassMin, SkyGroundConfig.PlainGrassMax, field)
            ? Grass
            : BlockType.Air;
    }

    // A clump of the sky mixes the kind of its own region with those of two others, unlike the surface's of one color
    private static ushort MixedFlowerAt(int x, int z, ulong hash) => (hash % 5) switch
    {
        0 => MeadowFlowers.KindAt(x + 211, z - 97),
        1 => MeadowFlowers.KindAt(x - 163, z + 241),
        _ => MeadowFlowers.KindAt(x, z),
    };
}
