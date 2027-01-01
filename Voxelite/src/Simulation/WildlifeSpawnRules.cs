using System;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation;

/// <summary>
/// Where one species of wild animal lives: the surface biomes it spawns in, how likely it is among the
/// species sharing a column (a relative weight), and whether it keeps to the
/// waterside (<see cref="NearWater"/>, except in the <see cref="AnywhereBiomes"/> where its haunt is the whole biome,
/// such as the jungle's damp air). A <see cref="Highland"/> species also roams a mountain column (one at or above the
/// height where a biome's own cover gives way to bare rock and snow); every other one keeps to the lowland its biome
/// actually shows, so a jungle's centipede never turns up on a bare peak that only the dithered climate calls jungle;
/// a <see cref="HighlandOnly"/> one (a <see cref="Highland"/> species too) lives on nothing but mountain columns (the
/// mountain goat, but for its second rule in the taiga).
/// A <see cref="Beach"/> species lives only on a beach column (<see cref="MobSpawner.IsBeach"/>: sand or gravel in the
/// shoreline band beside water). A species keeps its hours (<see cref="WildlifeSpecies.HoursOf"/>: the critters' day
/// or night), and a rule may keep narrower <see cref="Hours"/> of its own for a species that is about at any time
/// but turns up on the surface only then (a vulture arrives by day and roosts through the night; a giant scarab
/// comes out of its caves by night). A <see cref="Grove"/> species lives only in a bamboo forest
/// (<see cref="MobSpawner.IsBambooForest"/>).
/// </summary>
public readonly record struct WildlifeSpawnRule(WildlifeKind Kind, float Weight, Biome[] Biomes,
    bool NearWater = false, Biome[]? AnywhereBiomes = null, bool Highland = false, bool Beach = false,
    bool HighlandOnly = false, CritterHours Hours = CritterHours.Any,
    bool Grove = false)
{
    /// <summary>Whether the species spawns on a column of <paramref name="biome"/> that has surface water
    /// nearby or not (<paramref name="nearWater"/>), is a mountain column or not (<paramref name="highland"/>) and a
    /// beach or not (<paramref name="beach"/>) and in a bamboo forest or not (<paramref name="grove"/>), at a time whose night factor is <paramref name="night"/>
    /// (<c>DayCycle.NightFactor</c>).</summary>
    public bool LivesIn(Biome biome, bool nearWater, bool highland = false, float night = 0f, bool beach = false,
        bool grove = false) =>
        Array.IndexOf(Biomes, biome) >= 0
        && (!highland || Highland)
        && (highland || !HighlandOnly)
        && (beach || !Beach)
        && (grove || !Grove)
        && CritterHoursRule.Admits(WildlifeSpecies.HoursOf(Kind), night)
        && CritterHoursRule.Admits(Hours, night)
        && (nearWater || !NearWater || (AnywhereBiomes != null && Array.IndexOf(AnywhereBiomes, biome) >= 0));
}

/// <summary>
/// Where one species of the water lives: the water depth it needs over its column (<see cref="MinDepth"/>) and
/// whether it keeps to the sea (<see cref="OceanOnly"/>), lives in any water (a lake, a river, the sea) or, given
/// <see cref="FreshBiomes"/>, only in the fresh water (a lake, a river: anything but the ocean) of those land biomes;
/// and how likely it is among the species sharing a column (a relative weight).
/// </summary>
public readonly record struct SeaSpawnRule(WildlifeKind Kind, float Weight, int MinDepth, bool OceanOnly = true,
    Biome[]? FreshBiomes = null)
{
    /// <summary>Whether the species lives in water <paramref name="depth"/> blocks deep on a column of
    /// <paramref name="biome"/>.</summary>
    public bool LivesIn(Biome biome, int depth) =>
        depth >= MinDepth
        && (FreshBiomes != null
            ? biome != Biome.Ocean && Array.IndexOf(FreshBiomes, biome) >= 0
            : !OceanOnly || biome == Biome.Ocean);
}

/// <summary>
/// Which wild animal a surface spawn becomes (<see cref="Pick"/>): the species whose biomes hold the
/// column (the waterside ones only beside water), weighted against each other. GL-free; the numbers live in
/// <see cref="WildlifeConfig"/>.
/// </summary>
public static class WildlifeSpawnRules
{
    /// <summary>Every land species rule, the animals' (the wildlife manager's turns) and the surface critters' (the
    /// critter spawner's) alike. The fire wisp has none: it rises over lava, wherever that lies
    /// (<c>WildlifeManager</c>'s own search, <see cref="MobSpawner.TryFindLavaSpawn"/>).</summary>
    public static readonly WildlifeSpawnRule[] All =
    [
        new(WildlifeKind.Deer, WildlifeConfig.DeerSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Steppe], Highland: true),
        new(WildlifeKind.MountainGoat, WildlifeConfig.GoatSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Frozen, Biome.Steppe, Biome.Savanna, Biome.Jungle],
            Highland: true, HighlandOnly: true),
        // In the taiga it comes down to the ordinary ground too, a second rule of the species
        new(WildlifeKind.MountainGoat, WildlifeConfig.GoatTaigaSpawnWeight, [Biome.Taiga]),
        new(WildlifeKind.Cow, WildlifeConfig.CowSpawnWeight, [Biome.Forest, Biome.Steppe]),
        new(WildlifeKind.Panda, PandaConfig.SpawnWeight, [Biome.Jungle, Biome.Forest], Grove: true),
        new(WildlifeKind.Buffalo, WildlifeConfig.BuffaloSpawnWeight, [Biome.Frozen]),
        new(WildlifeKind.Moose, WildlifeConfig.MooseSpawnWeight, [Biome.Taiga]),
        new(WildlifeKind.SnowHare, WildlifeConfig.HareSpawnWeight, [Biome.Taiga, Biome.Frozen], Highland: true),
        new(WildlifeKind.Penguin, WildlifeConfig.PenguinSpawnWeight, [Biome.Frozen], NearWater: true),
        // The camel roams the whole desert sparsely and gathers by its water (an oasis): two rules of one species,
        // whose weights add up on a column with surface water near
        new(WildlifeKind.Camel, WildlifeConfig.CamelSpawnWeight, [Biome.Desert]),
        new(WildlifeKind.Camel, WildlifeConfig.CamelOasisSpawnWeight, [Biome.Desert], NearWater: true),
        new(WildlifeKind.Ostrich, WildlifeConfig.OstrichSpawnWeight, [Biome.Savanna]),
        new(WildlifeKind.Boar, WildlifeConfig.BoarSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Savanna]),
        new(WildlifeKind.DireBoar, WildlifeConfig.DireBoarSpawnWeight, [Biome.Forest, Biome.Taiga]),
        new(WildlifeKind.BrownBear, BearConfig.BrownSpawnWeight, [Biome.Forest]),
        // The cold lands' bear is met in both, more often on the frozen wasteland: two rules of one species
        new(WildlifeKind.PolarBear, BearConfig.PolarFrozenSpawnWeight, [Biome.Frozen], Highland: true),
        new(WildlifeKind.PolarBear, BearConfig.PolarTaigaSpawnWeight, [Biome.Taiga]),
        new(WildlifeKind.Crow, WildlifeConfig.CrowSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Frozen, Biome.Steppe, Biome.Savanna, Biome.Swamp],
            Highland: true),
        new(WildlifeKind.Owl, WildlifeConfig.OwlSpawnWeight, [Biome.Taiga]),
        new(WildlifeKind.Seagull, WildlifeConfig.SeagullSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle], NearWater: true,
            Beach: true),
        new(WildlifeKind.Parrot, WildlifeConfig.ParrotSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.Duck, WildlifeConfig.DuckSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle, Biome.Swamp, Biome.Mangrove],
            NearWater: true),
        new(WildlifeKind.Dragonfly, WildlifeConfig.DragonflySpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle, Biome.Swamp, Biome.Mangrove],
            NearWater: true, AnywhereBiomes: [Biome.Jungle, Biome.Swamp, Biome.Mangrove]),
        new(WildlifeKind.CorpseBloom, WildlifeConfig.BloomSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.Centipede, WildlifeConfig.CentipedeSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.JungleStalker, WildlifeConfig.StalkerSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.VenomSpitter, WildlifeConfig.SpitterSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.Scorchback, WildlifeConfig.ScorchbackSpawnWeight, [Biome.Charred]),
        new(WildlifeKind.FireSalamander, WildlifeConfig.SalamanderSpawnWeight, [Biome.Charred]),
        new(WildlifeKind.Firefly, WildlifeConfig.FireflySpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Jungle, Biome.Savanna, Biome.Steppe, Biome.Swamp, Biome.Mangrove]),
        new(WildlifeKind.Butterfly, WildlifeConfig.ButterflySpawnWeight,
            [Biome.Forest, Biome.Steppe, Biome.Savanna, Biome.Jungle]),
        new(WildlifeKind.Beetle, WildlifeConfig.BeetleSpawnWeight, [Biome.Desert, Biome.Savanna, Biome.Forest]),
        new(WildlifeKind.Frog, WildlifeConfig.FrogSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Savanna, Biome.Jungle, Biome.Swamp, Biome.Mangrove],
            NearWater: true, AnywhereBiomes: [Biome.Jungle, Biome.Swamp, Biome.Mangrove]),
        new(WildlifeKind.Moth, WildlifeConfig.MothSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle, Biome.Swamp]),
        new(WildlifeKind.EmberMoth, WildlifeConfig.EmberMothSpawnWeight, [Biome.Charred]),
        new(WildlifeKind.Bat, WildlifeConfig.BatSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle], Highland: true),
        new(WildlifeKind.Hummingbird, WildlifeConfig.HummingbirdSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.Mouse, WildlifeConfig.MouseSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Steppe, Biome.Savanna]),
        new(WildlifeKind.Squirrel, WildlifeConfig.SquirrelSpawnWeight, [Biome.Forest, Biome.Taiga]),
        new(WildlifeKind.Lizard, WildlifeConfig.LizardSpawnWeight, [Biome.Desert, Biome.Savanna]),
        new(WildlifeKind.Grasshopper, WildlifeConfig.GrasshopperSpawnWeight,
            [Biome.Steppe, Biome.Savanna, Biome.Forest]),
        new(WildlifeKind.Jerboa, WildlifeConfig.JerboaSpawnWeight, [Biome.Desert]),
        new(WildlifeKind.Tumbleweed, WildlifeConfig.TumbleweedSpawnWeight, [Biome.Steppe, Biome.Desert]),
        new(WildlifeKind.DartFrog, WildlifeConfig.DartFrogSpawnWeight, [Biome.Jungle]),
        new(WildlifeKind.Snail, WildlifeConfig.SnailSpawnWeight,
            [Biome.Forest, Biome.Taiga, Biome.Steppe, Biome.Jungle, Biome.Swamp], NearWater: true,
            AnywhereBiomes: [Biome.Jungle, Biome.Swamp]),
        new(WildlifeKind.HermitCrab, WildlifeConfig.HermitCrabSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle], NearWater: true,
            Beach: true),
        new(WildlifeKind.Scarab, WildlifeConfig.ScarabSpawnWeight, [Biome.Desert]),
        new(WildlifeKind.CinderBeetle, WildlifeConfig.CinderBeetleSpawnWeight, [Biome.Charred]),
        new(WildlifeKind.DungBeetle, WildlifeConfig.DungBeetleSpawnWeight, [Biome.Savanna]),
        new(WildlifeKind.Ladybug, WildlifeConfig.LadybugSpawnWeight, [Biome.Forest, Biome.Jungle]),
        new(WildlifeKind.Crab, WildlifeConfig.CrabSpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle], NearWater: true,
            Beach: true),
        // The crabs' king keeps to their beaches, rarely (a miniboss: the spawners ask MobCaps.AllowsMiniboss too)
        new(WildlifeKind.KingCrab, KingCrabConfig.SpawnWeight,
            [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Steppe, Biome.Savanna, Biome.Jungle], NearWater: true,
            Beach: true),
        // A wide beach is theirs: all over its sand, not only in the band beside the water, and more of them
        new(WildlifeKind.Crab, WildlifeConfig.BeachCrabSpawnWeight, [Biome.Beach]),
        new(WildlifeKind.HermitCrab, WildlifeConfig.BeachCrabSpawnWeight, [Biome.Beach]),
        new(WildlifeKind.Seagull, WildlifeConfig.BeachSeagullSpawnWeight, [Biome.Beach]),
        new(WildlifeKind.KingCrab, KingCrabConfig.SpawnWeight, [Biome.Beach]),
        // The frost lands' hunters: the frozen wasteland's alone, since the taiga is walked in leather (the ladder's zone 2)
        new(WildlifeKind.Yeti, YetiConfig.FrozenSpawnWeight, [Biome.Frozen], Highland: true),
        new(WildlifeKind.FrostStalker, FrostMobConfig.StalkerFrozenSpawnWeight, [Biome.Frozen], Highland: true),
        new(WildlifeKind.FrostWisp, FrostMobConfig.WispFrozenSpawnWeight, [Biome.Frozen], Highland: true),
        // The desert's scavenger arrives by day; the caves' giant scarab walks the sand by night
        new(WildlifeKind.Vulture, VultureConfig.SpawnWeight, [Biome.Desert], Hours: CritterHours.Day),
        new(WildlifeKind.GiantScarab, GiantScarabConfig.SurfaceSpawnWeight, [Biome.Desert], Hours: CritterHours.Night),
    ];

    /// <summary>Whether a column whose ground is at <paramref name="groundY"/> is a mountain one: at or above the
    /// height where worldgen strips a biome's cover to bare rock and raises the snow line
    /// (<see cref="TerrainGenerator.MountainRockHeight"/>), so nothing of the biome below shows there.</summary>
    public static bool IsHighland(int groundY) => groundY >= TerrainGenerator.MountainRockHeight;

    /// <summary>Every water species rule: the sea's, and fresh water's trout (the cold and temperate land's rivers
    /// and lakes) and catfish (the warm land's, swamps and mangroves too).</summary>
    public static readonly SeaSpawnRule[] Sea =
    [
        new(WildlifeKind.Cod, WildlifeConfig.CodSpawnWeight, WildlifeConfig.CodMinWaterDepthBlocks),
        new(WildlifeKind.Salmon, WildlifeConfig.SalmonSpawnWeight, WildlifeConfig.SalmonMinWaterDepthBlocks, OceanOnly: false),
        new(WildlifeKind.Tuna, WildlifeConfig.TunaSpawnWeight, WildlifeConfig.TunaMinWaterDepthBlocks),
        new(WildlifeKind.Shark, WildlifeConfig.SharkSpawnWeight, WildlifeConfig.SharkMinWaterDepthBlocks),
        new(WildlifeKind.Jellyfish, WildlifeConfig.JellyfishSpawnWeight, WildlifeConfig.JellyfishMinWaterDepthBlocks),
        new(WildlifeKind.Trout, FreshwaterFishConfig.TroutSpawnWeight, FreshwaterFishConfig.TroutMinWaterDepthBlocks,
            OceanOnly: false, FreshBiomes: [Biome.Forest, Biome.Taiga, Biome.Frozen, Biome.Steppe]),
        new(WildlifeKind.Catfish, FreshwaterFishConfig.CatfishSpawnWeight, FreshwaterFishConfig.CatfishMinWaterDepthBlocks,
            OceanOnly: false, FreshBiomes: [Biome.Forest, Biome.Steppe, Biome.Savanna, Biome.Jungle, Biome.Swamp, Biome.Mangrove]),
    ];

    /// <summary>
    /// The sea species a spawn in water <paramref name="depth"/> blocks deep on a column of <paramref name="biome"/>
    /// becomes for <paramref name="roll"/> (uniform in [0, 1)): one of those living there that
    /// <paramref name="available"/> holds, each as likely as its weight among them. Null when none lives there.
    /// </summary>
    public static SeaSpawnRule? PickSea(Biome biome, int depth, float roll, Func<WildlifeKind, bool> available) =>
        WeightedPick.Of(Sea, roll, rule => rule.LivesIn(biome, depth) && available(rule.Kind) ? rule.Weight : 0f);

    /// <summary>
    /// The rule of the species a spawn on a column of <paramref name="biome"/> becomes for
    /// <paramref name="roll"/> (uniform in [0, 1)), surface water being near it or not
    /// (<paramref name="nearWater"/>), the column being a mountain one or not (<paramref name="highland"/>,
    /// <see cref="IsHighland"/>) and a beach or not (<paramref name="beach"/>, <see cref="MobSpawner.IsBeach"/>) and in a
    /// bamboo forest or not (<paramref name="grove"/>, <see cref="MobSpawner.IsBambooForest"/>) at the
    /// night factor <paramref name="night"/>: one of the species living there then
    /// that <paramref name="available"/> holds (its content is registered), each as likely as its weight among them.
    /// Null when none lives there.
    /// </summary>
    public static WildlifeSpawnRule? Pick(Biome biome, bool nearWater, float roll, Func<WildlifeKind, bool> available,
        bool highland = false, float night = 0f, bool beach = false, bool grove = false) =>
        WeightedPick.Of(All, roll, rule =>
            rule.LivesIn(biome, nearWater, highland, night, beach, grove) && available(rule.Kind) ? rule.Weight : 0f);
}
