using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife.Sky;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>The animals of the wild, in the order their entity names are listed
/// (<see cref="WildlifeSpecies.Names"/>) and their network kinds follow.</summary>
public enum WildlifeKind : byte
{
    Deer = 0,
    Boar = 1,
    DireBoar = 2,
    Crow = 3,
    Dragonfly = 4,
    CorpseBloom = 5,
    Centipede = 6,
    Cod = 7,
    Salmon = 8,
    Tuna = 9,
    Shark = 10,
    Jellyfish = 11,
    Scorchback = 12,
    JungleStalker = 13,
    VenomSpitter = 14,
    FireSalamander = 15,
    FireWisp = 16,
    SkyJellyfish = 17,
    Firefly = 18,
    Butterfly = 19,
    Beetle = 20,
    Frog = 21,
    Crab = 22,
    Moth = 23,
    EmberMoth = 24,
    FrostMoth = 25,
    AshMoth = 26,
    Scarab = 27,
    CinderBeetle = 28,
    DungBeetle = 29,
    Ladybug = 30,
    EmberFly = 31,
    Snail = 32,
    CrystalSnail = 33,
    HermitCrab = 34,
    SkullCrab = 35,
    Mouse = 36,
    Lizard = 37,
    Grasshopper = 38,
    Jerboa = 39,
    DartFrog = 40,
    MountainGoat = 41,
    SnowHare = 42,
    Penguin = 43,
    CaveRat = 44,
    PlagueRat = 45,
    Owl = 46,
    Seagull = 47,
    Parrot = 48,
    Bat = 49,
    CaveBat = 50,
    Hummingbird = 51,
    WindSeed = 52,
    Duck = 53,
    WaterStrider = 54,
    Earthworm = 55,
    Tumbleweed = 56,
    Squirrel = 57,
    Camel = 58,
    Trout = 59,
    Catfish = 60,
    KingCrab = 61,
    Yeti = 62,
    FrostStalker = 63,
    FrostWisp = 64,
    Vulture = 65,
    GiantScarab = 66,
    SkyManta = 67,
    CloudSheep = 68,
    ShrineFox = 69,
    Buffalo = 70,
    Cow = 71,
    GiantWasp = 72,
    Raptor = 73,
    Pterodactyl = 74,
    Triceratops = 75,
    TRex = 76,
    BrownBear = 77,
    PolarBear = 78,
    Moose = 79,
    Panda = 80,
    Ostrich = 81,
}

/// <summary>
/// The one table of the wild animals: a <see cref="WildlifeSpeciesInfo"/> row for each <see cref="WildlifeKind"/>
/// (its entity name, how to build its <see cref="Animal"/>, its content contract, its body size, how it moves and,
/// for a critter, its hours and group), so the manager, the spawners, the saves, the network mirror, the renderer
/// and DevStudio all take a new species from here instead of naming it.
/// </summary>
public static class WildlifeSpecies
{
    // One row per WildlifeKind, in its order
    private static readonly WildlifeSpeciesInfo[] Table =
    [
        new(Deer.EntityName, (t, p, s) => new Deer(t, p, s), Deer.ValidateContent,
            WildlifeConfig.DeerHeight, WildlifeConfig.DeerHalfExtent),
        Charger(Boar.EntityName, WildlifeKind.Boar),
        Charger(Boar.DireEntityName, WildlifeKind.DireBoar),
        new(Crow.EntityName, (t, p, s) => new Crow(t, p, s), Crow.ValidateContent,
            WildlifeConfig.CrowHeight, WildlifeConfig.CrowHalfExtent, Flies: true),
        new(Dragonfly.EntityName, (t, p, s) => new Dragonfly(t, p, s), Dragonfly.ValidateContent,
            WildlifeConfig.DragonflyHeight, WildlifeConfig.DragonflyHalfExtent, Flies: true),
        new(CorpseBloom.EntityName, (t, p, s) => new CorpseBloom(t, p, s), CorpseBloom.ValidateContent,
            WildlifeConfig.BloomHeight, WildlifeConfig.BloomHalfExtent),
        new(Centipede.EntityName, (t, p, s) => new Centipede(t, p, s), Centipede.ValidateContent,
            WildlifeConfig.CentipedeBodySize, WildlifeConfig.CentipedeBodySize * 0.5f),
        Fish(Wildlife.Fish.CodName, WildlifeKind.Cod),
        Fish(Wildlife.Fish.SalmonName, WildlifeKind.Salmon),
        Fish(Wildlife.Fish.TunaName, WildlifeKind.Tuna),
        new(Shark.EntityName, (t, p, s) => new Shark(t, p, s), Shark.ValidateContent,
            WildlifeConfig.SharkHeight, WildlifeConfig.SharkHalfExtent, Swims: true),
        new(Jellyfish.EntityName, (t, p, s) => new Jellyfish(t, p, s), Jellyfish.ValidateContent,
            WildlifeConfig.JellyfishHeight, WildlifeConfig.JellyfishHalfExtent, Swims: true),
        new(Scorchback.EntityName, (t, p, s) => new Scorchback(t, p, s), Scorchback.ValidateContent,
            WildlifeConfig.ScorchbackHeight, WildlifeConfig.ScorchbackHalfExtent),
        new(JungleStalker.EntityName, (t, p, s) => new JungleStalker(t, p, s), JungleStalker.ValidateContent,
            WildlifeConfig.StalkerHeight, WildlifeConfig.StalkerHalfExtent),
        new(VenomSpitter.EntityName, (t, p, s) => new VenomSpitter(t, p, s), VenomSpitter.ValidateContent,
            WildlifeConfig.SpitterHeight, WildlifeConfig.SpitterHalfExtent),
        new(FireSalamander.EntityName, (t, p, s) => new FireSalamander(t, p, s), FireSalamander.ValidateContent,
            WildlifeConfig.SalamanderHeight, WildlifeConfig.SalamanderHalfExtent),
        new(FireWisp.EntityName, (t, p, s) => new FireWisp(t, p, s), FireWisp.ValidateContent,
            WildlifeConfig.WispHeight, WildlifeConfig.WispHalfExtent, Flies: true),
        new(SkyJellyfish.EntityName, (t, p, s) => new SkyJellyfish(t, p, s), SkyJellyfish.ValidateContent,
            WildlifeConfig.SkyJellyHeight, WildlifeConfig.SkyJellyHalfExtent, Flies: true),
        Glowfly(Firefly.FireflyName, WildlifeKind.Firefly, CritterHours.Night,
            WildlifeConfig.FireflyGroupMin, WildlifeConfig.FireflyGroupMax),
        new(Butterfly.EntityName, (t, p, s) => new Butterfly(t, p, s), Butterfly.ValidateContent,
            WildlifeConfig.ButterflyHeight, WildlifeConfig.ButterflyHalfExtent, Flies: true, Critter: true,
            Hours: CritterHours.Day, GroupMin: WildlifeConfig.ButterflyGroupMin, GroupMax: WildlifeConfig.ButterflyGroupMax),
        BeetleKin(Beetle.BeetleName, WildlifeKind.Beetle, CritterHours.Day),
        FrogKin(Frog.FrogName, WildlifeKind.Frog),
        new(Crab.EntityName, (t, p, s) => new Crab(t, p, s), Crab.ValidateContent,
            WildlifeConfig.CrabHeight, WildlifeConfig.CrabHalfExtent),
        MothKin(Moth.MothName, WildlifeKind.Moth, CritterHours.Night, WildlifeConfig.MothGroupMin, WildlifeConfig.MothGroupMax),
        MothKin(Moth.EmberName, WildlifeKind.EmberMoth, CritterHours.Night, WildlifeConfig.MothGroupMin, WildlifeConfig.MothGroupMax),
        MothKin(Moth.FrostName, WildlifeKind.FrostMoth, CritterHours.Any, WildlifeConfig.MothGroupMin, WildlifeConfig.MothGroupMax),
        MothKin(Moth.AshName, WildlifeKind.AshMoth, CritterHours.Any, WildlifeConfig.AshMothGroupMin, WildlifeConfig.AshMothGroupMax),
        BeetleKin(Beetle.ScarabName, WildlifeKind.Scarab, CritterHours.Day),
        BeetleKin(Beetle.CinderName, WildlifeKind.CinderBeetle, CritterHours.Any),
        BeetleKin(Beetle.DungName, WildlifeKind.DungBeetle, CritterHours.Day),
        BeetleKin(Beetle.LadybugName, WildlifeKind.Ladybug, CritterHours.Day),
        Glowfly(Firefly.EmberName, WildlifeKind.EmberFly, CritterHours.Any,
            WildlifeConfig.EmberFlyGroupMin, WildlifeConfig.EmberFlyGroupMax),
        Shelled(ShellCritter.SnailName, WildlifeKind.Snail),
        Shelled(ShellCritter.CrystalSnailName, WildlifeKind.CrystalSnail),
        Shelled(ShellCritter.HermitCrabName, WildlifeKind.HermitCrab),
        Shelled(ShellCritter.SkullCrabName, WildlifeKind.SkullCrab),
        Skittish(SkittishCritter.MouseName, WildlifeKind.Mouse, CritterHours.Any),
        Skittish(SkittishCritter.LizardName, WildlifeKind.Lizard, CritterHours.Day),
        Skittish(SkittishCritter.GrasshopperName, WildlifeKind.Grasshopper, CritterHours.Day),
        Skittish(SkittishCritter.JerboaName, WildlifeKind.Jerboa, CritterHours.Night),
        FrogKin(Frog.DartName, WildlifeKind.DartFrog),
        Grazer(Deer.GoatName, WildlifeKind.MountainGoat),
        Grazer(Deer.HareName, WildlifeKind.SnowHare),
        Grazer(Deer.PenguinName, WildlifeKind.Penguin),
        RatKin(Rat.RatName, WildlifeKind.CaveRat),
        RatKin(Rat.PlagueName, WildlifeKind.PlagueRat),
        BirdKin(Bird.OwlName, WildlifeKind.Owl),
        BirdKin(Bird.SeagullName, WildlifeKind.Seagull),
        BirdKin(Bird.ParrotName, WildlifeKind.Parrot, WildlifeConfig.ParrotGroupMin, WildlifeConfig.ParrotGroupMax),
        BatKin(Bat.BatName, WildlifeKind.Bat, CritterHours.Night, WildlifeConfig.BatGroupMin, WildlifeConfig.BatGroupMax),
        BatKin(Bat.CaveBatName, WildlifeKind.CaveBat, CritterHours.Any, WildlifeConfig.CaveBatGroupMin,
            WildlifeConfig.CaveBatGroupMax),
        new(Hummingbird.EntityName, (t, p, s) => new Hummingbird(t, p, s), Hummingbird.ValidateContent,
            WildlifeConfig.HummingbirdHeight, WildlifeConfig.HummingbirdHalfExtent, Flies: true, Critter: true,
            Hours: CritterHours.Day, GroupMin: WildlifeConfig.HummingbirdGroupMin,
            GroupMax: WildlifeConfig.HummingbirdGroupMax),
        new(WindSeed.EntityName, (t, p, s) => new WindSeed(t, p, s), WindSeed.ValidateContent,
            WildlifeConfig.WindSeedHeight, WildlifeConfig.WindSeedHalfExtent, Flies: true, Critter: true,
            GroupMin: WildlifeConfig.WindSeedGroupMin, GroupMax: WildlifeConfig.WindSeedGroupMax),
        BirdKin(Bird.DuckName, WildlifeKind.Duck, WildlifeConfig.DuckGroupMin, WildlifeConfig.DuckGroupMax),
        new(WaterStrider.EntityName, (t, p, s) => new WaterStrider(t, p, s), WaterStrider.ValidateContent,
            WildlifeConfig.StriderHeight, WildlifeConfig.StriderHalfExtent, Critter: true,
            GroupMin: WildlifeConfig.StriderGroupMin, GroupMax: WildlifeConfig.StriderGroupMax),
        new(Earthworm.EntityName, (t, p, s) => new Earthworm(t, p, s), Earthworm.ValidateContent,
            WildlifeConfig.EarthwormHeight, WildlifeConfig.EarthwormHalfExtent, Critter: true),
        new(Tumbleweed.EntityName, (t, p, s) => new Tumbleweed(t, p, s), Tumbleweed.ValidateContent,
            WildlifeConfig.TumbleweedSize, WildlifeConfig.TumbleweedSize * 0.5f, Critter: true,
            GroupMin: WildlifeConfig.TumbleweedGroupMin, GroupMax: WildlifeConfig.TumbleweedGroupMax),
        new(Squirrel.EntityName, (t, p, s) => new Squirrel(t, p, s), Squirrel.ValidateContent,
            WildlifeConfig.SquirrelHeight, WildlifeConfig.SquirrelHalfExtent, Critter: true, Hours: CritterHours.Day,
            GroupMin: WildlifeConfig.SquirrelGroupMin, GroupMax: WildlifeConfig.SquirrelGroupMax),
        Grazer(Deer.CamelName, WildlifeKind.Camel, WildlifeConfig.CamelGroupMin, WildlifeConfig.CamelGroupMax),
        Fish(Wildlife.Fish.TroutName, WildlifeKind.Trout),
        Fish(Wildlife.Fish.CatfishName, WildlifeKind.Catfish),
        new(KingCrab.EntityName, (t, p, s) => new KingCrab(t, p, s), KingCrab.ValidateContent,
            KingCrabConfig.Height, KingCrabConfig.HalfExtent),
        new(Yeti.EntityName, (t, p, s) => new Yeti(t, p, s), Yeti.ValidateContent,
            YetiConfig.Height, YetiConfig.HalfExtent, GroupMin: YetiConfig.GroupMin, GroupMax: YetiConfig.GroupMax),
        new(JungleStalker.FrostEntityName, (t, p, s) => new JungleStalker(t, p, s, WildlifeKind.FrostStalker),
            JungleStalker.ValidateContent, FrostMobConfig.StalkerHeight, FrostMobConfig.StalkerHalfExtent,
            GroupMin: FrostMobConfig.StalkerGroupMin, GroupMax: FrostMobConfig.StalkerGroupMax),
        new(FrostWisp.EntityName, (t, p, s) => new FrostWisp(t, p, s), FrostWisp.ValidateContent,
            FrostMobConfig.WispHeight, FrostMobConfig.WispHalfExtent, Flies: true,
            GroupMin: FrostMobConfig.WispGroupMin, GroupMax: FrostMobConfig.WispGroupMax),
        new(Vulture.EntityName, (t, p, s) => new Vulture(t, p, s), Vulture.ValidateContent,
            VultureConfig.Height, VultureConfig.HalfExtent, Flies: true,
            GroupMin: VultureConfig.GroupMin, GroupMax: VultureConfig.GroupMax),
        new(GiantScarab.EntityName, (t, p, s) => new GiantScarab(t, p, s), GiantScarab.ValidateContent,
            GiantScarabConfig.Height, GiantScarabConfig.HalfExtent, HostileCap: true),
        new(SkyManta.EntityName, (t, p, s) => new SkyManta(t, p, s), SkyManta.ValidateContent,
            SkyMantaConfig.Height, SkyMantaConfig.HalfExtent, Flies: true),
        new(CloudSheep.EntityName, (t, p, s) => new CloudSheep(t, p, s), CloudSheep.ValidateContent,
            CloudSheepConfig.Height, CloudSheepConfig.HalfExtent),
        new(ShrineFox.EntityName, (t, p, s) => new ShrineFox(t, p, s), ShrineFox.ValidateContent,
            ShrineFoxConfig.Height, ShrineFoxConfig.HalfExtent),
        Charger(Boar.BuffaloName, WildlifeKind.Buffalo, WildlifeConfig.BuffaloGroupMin, WildlifeConfig.BuffaloGroupMax),
        Grazer(Deer.CowName, WildlifeKind.Cow, WildlifeConfig.CowGroupMin, WildlifeConfig.CowGroupMax),
        new(GiantWasp.EntityName, (t, p, s) => new GiantWasp(t, p, s), GiantWasp.ValidateContent,
            WaspConfig.Height, WaspConfig.HalfExtent, Flies: true),
        new(Raptor.EntityName, (t, p, s) => new Raptor(t, p, s), Raptor.ValidateContent,
            RaptorConfig.Height, RaptorConfig.HalfExtent, HostileCap: true,
            GroupMin: DinosaurSpawnConfig.RaptorPackMin, GroupMax: DinosaurSpawnConfig.RaptorPackMax),
        new(Pterodactyl.EntityName, (t, p, s) => new Pterodactyl(t, p, s), Pterodactyl.ValidateContent,
            PterodactylConfig.Height, PterodactylConfig.HalfExtent, Flies: true, HostileCap: true,
            GroupMin: DinosaurSpawnConfig.PterodactylMin, GroupMax: DinosaurSpawnConfig.PterodactylMax),
        new(Triceratops.EntityName, (t, p, s) => new Triceratops(t, p, s), Triceratops.ValidateContent,
            TriceratopsConfig.Height, TriceratopsConfig.HalfExtent,
            GroupMin: DinosaurSpawnConfig.TriceratopsMin, GroupMax: DinosaurSpawnConfig.TriceratopsMax),
        new(TRex.EntityName, (t, p, s) => new TRex(t, p, s), TRex.ValidateContent, TRexConfig.Height, TRexConfig.HalfExtent),
        BearKin(Bear.BrownName, WildlifeKind.BrownBear),
        BearKin(Bear.PolarName, WildlifeKind.PolarBear),
        Charger(Boar.MooseName, WildlifeKind.Moose, WildlifeConfig.MooseGroupMin, WildlifeConfig.MooseGroupMax),
        Grazer(Deer.PandaName, WildlifeKind.Panda, PandaConfig.GroupMin, PandaConfig.GroupMax),
        Grazer(Deer.OstrichName, WildlifeKind.Ostrich, WildlifeConfig.OstrichGroupMin, WildlifeConfig.OstrichGroupMax),
    ];

    private static WildlifeSpeciesInfo BearKin(string name, WildlifeKind kind) =>
        new(name, (t, p, s) => new Bear(t, p, kind, s), Bear.ValidateContent,
            Bear.TuningOf(kind).Height, Bear.TuningOf(kind).HalfExtent);

    private static WildlifeSpeciesInfo Charger(string name, WildlifeKind kind, int groupMin = 1, int groupMax = 1) =>
        new(name, (t, p, s) => new Boar(t, p, kind, s), Boar.ValidateContent,
            Boar.TuningOf(kind).Height, Boar.TuningOf(kind).HalfExtent, GroupMin: groupMin, GroupMax: groupMax);

    private static WildlifeSpeciesInfo BatKin(string name, WildlifeKind kind, CritterHours hours, int groupMin,
        int groupMax) =>
        new(name, (t, p, s) => new Bat(t, p, kind, s), Bat.ValidateContent, WildlifeConfig.BatHeight,
            WildlifeConfig.BatHalfExtent, Flies: true, Critter: true, Hours: hours, GroupMin: groupMin,
            GroupMax: groupMax);

    private static WildlifeSpeciesInfo BirdKin(string name, WildlifeKind kind, int groupMin = 1, int groupMax = 1) =>
        new(name, (t, p, s) => new Bird(t, p, kind, s), Bird.ValidateContent, Bird.TuningOf(kind).Height,
            Bird.TuningOf(kind).HalfExtent, Flies: true, GroupMin: groupMin, GroupMax: groupMax);

    private static WildlifeSpeciesInfo RatKin(string name, WildlifeKind kind) =>
        new(name, (t, p, s) => new Rat(t, p, kind, s), Rat.ValidateContent, Rat.HeightOf(kind), Rat.HalfExtentOf(kind),
            HostileCap: true);

    private static WildlifeSpeciesInfo Grazer(string name, WildlifeKind kind, int groupMin = 1, int groupMax = 1) =>
        new(name, (t, p, s) => new Deer(t, p, kind, s), Deer.ValidateContent,
            Deer.TuningOf(kind).Height, Deer.TuningOf(kind).HalfExtent, GroupMin: groupMin, GroupMax: groupMax);

    private static WildlifeSpeciesInfo FrogKin(string name, WildlifeKind kind) =>
        new(name, (t, p, s) => new Frog(t, p, kind, s), Frog.ValidateContent,
            WildlifeConfig.FrogHeight, WildlifeConfig.FrogHalfExtent, Critter: true,
            GroupMin: WildlifeConfig.FrogGroupMin, GroupMax: WildlifeConfig.FrogGroupMax);

    private static WildlifeSpeciesInfo Skittish(string name, WildlifeKind kind, CritterHours hours) =>
        new(name, (t, p, s) => new SkittishCritter(t, p, kind, s), SkittishCritter.ValidateContent,
            SkittishCritter.TuningOf(kind).Height, SkittishCritter.TuningOf(kind).HalfExtent, Critter: true,
            Hours: hours, GroupMin: WildlifeConfig.SkittishGroupMin, GroupMax: WildlifeConfig.SkittishGroupMax);

    private static WildlifeSpeciesInfo Shelled(string name, WildlifeKind kind) =>
        new(name, (t, p, s) => new ShellCritter(t, p, kind, s), ShellCritter.ValidateContent,
            ShellCritter.HeightOf(kind), ShellCritter.HalfExtentOf(kind), Critter: true,
            GroupMin: WildlifeConfig.ShellGroupMin, GroupMax: WildlifeConfig.ShellGroupMax);

    private static WildlifeSpeciesInfo Fish(string name, WildlifeKind kind) =>
        new(name, (t, p, s) => new Fish(t, p, kind, s), Wildlife.Fish.ValidateContent,
            Wildlife.Fish.HeightOf(kind), Wildlife.Fish.HalfExtentOf(kind), Swims: true);

    private static WildlifeSpeciesInfo MothKin(string name, WildlifeKind kind, CritterHours hours, int groupMin,
        int groupMax) =>
        new(name, (t, p, s) => new Moth(t, p, kind, s), Moth.ValidateContent,
            WildlifeConfig.MothHeight, WildlifeConfig.MothHalfExtent, Flies: true, Critter: true, Hours: hours,
            GroupMin: groupMin, GroupMax: groupMax);

    private static WildlifeSpeciesInfo BeetleKin(string name, WildlifeKind kind, CritterHours hours) =>
        new(name, (t, p, s) => new Beetle(t, p, kind, s), Beetle.ValidateContent,
            Beetle.HeightOf(kind), Beetle.HalfExtentOf(kind), Critter: true, Hours: hours,
            GroupMin: WildlifeConfig.BeetleGroupMin, GroupMax: WildlifeConfig.BeetleGroupMax);

    private static WildlifeSpeciesInfo Glowfly(string name, WildlifeKind kind, CritterHours hours, int groupMin,
        int groupMax) =>
        new(name, (t, p, s) => new Firefly(t, p, kind, s), Firefly.ValidateContent,
            WildlifeConfig.FireflyHeight, WildlifeConfig.FireflyHalfExtent, Flies: true, Critter: true, Hours: hours,
            GroupMin: groupMin, GroupMax: groupMax);

    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>), indexed by <see cref="WildlifeKind"/>.</summary>
    public static readonly string[] Names = Table.Select(static row => row.Name).ToArray();

    private static WildlifeSpeciesInfo Of(WildlifeKind kind) => Table[(int)kind];

    /// <summary>The species an entity name belongs to, or null for any other entity.</summary>
    public static WildlifeKind? KindOf(string name)
    {
        for (var i = 0; i < Names.Length; i++)
            if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase))
                return (WildlifeKind)i;
        return null;
    }

    /// <summary>The entity name of <paramref name="kind"/>.</summary>
    public static string NameOf(WildlifeKind kind) => Names[(int)kind];

    /// <summary>A new animal of <paramref name="type"/>'s species with its body center at
    /// <paramref name="position"/>, or null when the type is not a wild animal.</summary>
    public static Animal? Create(EntityType type, Vector3 position, bool spawnIn = true) =>
        KindOf(type.Name) is { } kind ? Of(kind).Create(type, position, spawnIn) : null;

    /// <summary>Throws, naming the model file, unless <paramref name="type"/>'s model has the groups, clips
    /// and events its species plays; does nothing for an entity that is not a wild animal.</summary>
    public static void ValidateContent(EntityType type)
    {
        if (KindOf(type.Name) is { } kind) Of(kind).Validate(type);
    }

    /// <summary>The body height of the named species (where a spawn puts its center above its feet), or 0
    /// for an entity that is not a wild animal.</summary>
    public static float HeightOf(string name) => KindOf(name) is { } kind ? Of(kind).Height : 0f;

    /// <summary>Half the horizontal edge of the named species' body, or 0 for an entity that is not a wild animal.</summary>
    public static float HalfExtentOf(string name) => KindOf(name) is { } kind ? Of(kind).HalfExtent : 0f;

    /// <summary>Whether <paramref name="kind"/> is a flyer, which spawns in the air over its column.</summary>
    public static bool Flies(WildlifeKind kind) => Of(kind).Flies;

    /// <summary>Whether <paramref name="name"/> is a species that flies; false for any other entity.</summary>
    public static bool Flies(string name) => KindOf(name) is { } kind && Flies(kind);

    /// <summary>Whether <paramref name="kind"/> is an animal of the sea (<see cref="AquaticAnimal"/>), which spawns
    /// in the water of a column rather than on its ground.</summary>
    public static bool Swims(WildlifeKind kind) => Of(kind).Swims;

    /// <summary>Whether <paramref name="kind"/> is a critter (<see cref="FlyingCritter"/>, <see cref="Critter"/>): one
    /// hit point, harmless, never a champion, spawned in a group.</summary>
    public static bool IsCritter(WildlifeKind kind) => Of(kind).Critter;

    /// <summary>Whether <paramref name="kind"/> spawns, crowds and fades out as an enemy (a rat, a giant scarab), though
    /// it runs with the animals: it fills the hostile caps (<see cref="MobCaps"/>) and despawns when idle far from
    /// everybody.</summary>
    public static bool FillsHostileCap(WildlifeKind kind) => Of(kind).HostileCap;

    /// <summary>Whether <paramref name="kind"/> is a critter of the water's surface: its spawner places it on open
    /// water instead of dry ground (the water strider).</summary>
    public static bool LivesOnWater(WildlifeKind kind) => kind == WildlifeKind.WaterStrider;

    /// <summary>Whether a step squashes <paramref name="kind"/>: a critter of the ground no taller than
    /// <see cref="WildlifeConfig.CritterSquashMaxHeight"/> (a beetle, never a frog or anything that flies).</summary>
    public static bool IsSquashable(WildlifeKind kind) =>
        Of(kind) is { Critter: true, Flies: false } row && row.Height <= WildlifeConfig.CritterSquashMaxHeight;

    /// <summary>Whether light draws <paramref name="kind"/> (<see cref="Moth.DrawOf"/>), so its spawner also looks
    /// for it on lit ground near a player (the critter spawner's lamp turn).</summary>
    public static bool IsLightDrawn(WildlifeKind kind) => Moth.DrawOf(kind) != LightDraw.None;

    /// <summary>When <paramref name="kind"/> is about: a critter of the day or of the night in its own hours, every
    /// other species at any hour.</summary>
    public static CritterHours HoursOf(WildlifeKind kind) => Of(kind).Hours;

    /// <summary>How many of <paramref name="kind"/> one spawn places, smallest and largest: a critter's group, one of
    /// anything else.</summary>
    public static (int Min, int Max) GroupOf(WildlifeKind kind) => (Of(kind).GroupMin, Of(kind).GroupMax);
}
