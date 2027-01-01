using System;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Simulation;

/// <summary>
/// Where one species of critter lives off the surface: the biomes of its realm (a cave, a hell or a sky biome) it
/// spawns in and how likely it is among the species sharing a floor (a relative weight). It keeps its hours there as
/// anywhere (<see cref="WildlifeSpecies.HoursOf"/>). The surface critters' rules are the animals' own
/// (<see cref="WildlifeSpawnRule"/>).
/// </summary>
public readonly record struct RealmCritterRule<TBiome>(WildlifeKind Kind, float Weight, TBiome[] Biomes)
    where TBiome : struct, Enum
{
    /// <summary>Whether the species spawns on a floor of <paramref name="biome"/> at a time whose night factor is
    /// <paramref name="night"/> (<c>DayCycle.NightFactor</c>).</summary>
    public bool LivesIn(TBiome biome, float night) =>
        Array.IndexOf(Biomes, biome) >= 0 && CritterHoursRule.Admits(WildlifeSpecies.HoursOf(Kind), night);
}

/// <summary>
/// Which critter a spawn off the surface becomes (<see cref="Pick"/>): the species whose biomes hold the floor,
/// weighted against each other. GL-free; the numbers live in <see cref="WildlifeConfig"/>.
/// </summary>
public static class CritterSpawnRules
{
    /// <summary>Every cave critter rule.</summary>
    public static readonly RealmCritterRule<CaveBiome>[] Cave =
    [
        new(WildlifeKind.FrostMoth, WildlifeConfig.FrostMothSpawnWeight, [CaveBiome.FrozenEcho]),
        new(WildlifeKind.Scarab, WildlifeConfig.ScarabCaveSpawnWeight, [CaveBiome.DesertEcho]),
        new(WildlifeKind.CrystalSnail, WildlifeConfig.CrystalSnailSpawnWeight, [CaveBiome.Crystal]),
        new(WildlifeKind.CinderBeetle, WildlifeConfig.CinderBeetleCaveSpawnWeight, [CaveBiome.MagmaDeep]),
        new(WildlifeKind.Firefly, WildlifeConfig.FireflyUnderJungleSpawnWeight, [CaveBiome.UnderJungle]),
        new(WildlifeKind.CaveBat, WildlifeConfig.CaveBatSpawnWeight, Enum.GetValues<CaveBiome>()),
    ];

    /// <summary>The night factor a critter in <paramref name="cave"/> keeps its hours by: the underground jungle never
    /// sees the sun, so its night creatures are out at any hour; every other cave goes by the world's.</summary>
    public static float NightIn(CaveBiome cave, float night) => cave == CaveBiome.UnderJungle ? 1f : night;

    /// <summary>Every rule of the critters of the water's surface (a pond, a lake, a river; never the sea), by the
    /// biome of the water's column.</summary>
    public static readonly RealmCritterRule<Biome>[] WaterSurface =
    [
        new(WildlifeKind.WaterStrider, WildlifeConfig.StriderSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle, Biome.Swamp, Biome.Mangrove]),
    ];

    /// <summary>Every sky critter rule.</summary>
    public static readonly RealmCritterRule<SkyBiome>[] Sky =
    [
        new(WildlifeKind.WindSeed, WildlifeConfig.WindSeedSpawnWeight, [SkyBiome.Meadow]),
    ];

    /// <summary>Every hell critter rule.</summary>
    public static readonly RealmCritterRule<HellBiome>[] Hell =
    [
        new(WildlifeKind.AshMoth, WildlifeConfig.AshMothSpawnWeight, [HellBiome.Ashlands]),
        new(WildlifeKind.EmberFly, WildlifeConfig.EmberFlySpawnWeight, [HellBiome.MagmaCaverns]),
        new(WildlifeKind.SkullCrab, WildlifeConfig.SkullCrabSpawnWeight, [HellBiome.Ashlands]),
    ];

    /// <summary>
    /// The species a spawn on a floor of <paramref name="biome"/> becomes for <paramref name="roll"/> (uniform in
    /// [0, 1)) at the night factor <paramref name="night"/>: one of the <paramref name="rules"/> living there then
    /// that <paramref name="available"/> holds (its content is registered), each as likely as its weight among them.
    /// Null when none lives there.
    /// </summary>
    public static WildlifeKind? Pick<TBiome>(RealmCritterRule<TBiome>[] rules, TBiome biome, float night, float roll,
        Func<WildlifeKind, bool> available) where TBiome : struct, Enum =>
        WeightedPick.Of(rules, roll, rule => rule.LivesIn(biome, night) && available(rule.Kind) ? rule.Weight : 0f)?.Kind;
}
