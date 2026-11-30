using System;
using System.Numerics;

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
}

/// <summary>
/// The one table of the wild animals: each <see cref="WildlifeKind"/>'s entity name, how to build its
/// <see cref="Animal"/>, its content contract and its body height, so the manager, the saves, the network
/// mirror, the renderer and DevStudio all take a new species from here instead of naming it.
/// </summary>
public static class WildlifeSpecies
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>), indexed by <see cref="WildlifeKind"/>.</summary>
    public static readonly string[] Names =
        [Deer.EntityName, Boar.EntityName, Boar.DireEntityName, Crow.EntityName, Dragonfly.EntityName,
         CorpseBloom.EntityName, Centipede.EntityName, Fish.CodName, Fish.SalmonName, Fish.TunaName, Shark.EntityName,
         Jellyfish.EntityName, Scorchback.EntityName, JungleStalker.EntityName, VenomSpitter.EntityName,
         FireSalamander.EntityName, FireWisp.EntityName, SkyJellyfish.EntityName, Firefly.EntityName,
         Butterfly.EntityName, Beetle.EntityName, Frog.EntityName, Crab.EntityName,
         Moth.MothName, Moth.EmberName, Moth.FrostName, Moth.AshName];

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
    public static Animal? Create(EntityType type, Vector3 position, bool spawnIn = true) => KindOf(type.Name) switch
    {
        WildlifeKind.Deer => new Deer(type, position, spawnIn),
        WildlifeKind.Boar => new Boar(type, position, dire: false, spawnIn),
        WildlifeKind.DireBoar => new Boar(type, position, dire: true, spawnIn),
        WildlifeKind.Crow => new Crow(type, position, spawnIn),
        WildlifeKind.Dragonfly => new Dragonfly(type, position, spawnIn),
        WildlifeKind.CorpseBloom => new CorpseBloom(type, position, spawnIn),
        WildlifeKind.Centipede => new Centipede(type, position, spawnIn),
        WildlifeKind.Cod or WildlifeKind.Salmon or WildlifeKind.Tuna => new Fish(type, position, KindOf(type.Name)!.Value, spawnIn),
        WildlifeKind.Shark => new Shark(type, position, spawnIn),
        WildlifeKind.Jellyfish => new Jellyfish(type, position, spawnIn),
        WildlifeKind.Scorchback => new Scorchback(type, position, spawnIn),
        WildlifeKind.JungleStalker => new JungleStalker(type, position, spawnIn),
        WildlifeKind.VenomSpitter => new VenomSpitter(type, position, spawnIn),
        WildlifeKind.FireSalamander => new FireSalamander(type, position, spawnIn),
        WildlifeKind.FireWisp => new FireWisp(type, position, spawnIn),
        WildlifeKind.SkyJellyfish => new SkyJellyfish(type, position, spawnIn),
        WildlifeKind.Firefly => new Firefly(type, position, spawnIn),
        WildlifeKind.Butterfly => new Butterfly(type, position, spawnIn),
        WildlifeKind.Beetle => new Beetle(type, position, spawnIn),
        WildlifeKind.Frog => new Frog(type, position, spawnIn),
        WildlifeKind.Crab => new Crab(type, position, spawnIn),
        WildlifeKind.Moth or WildlifeKind.EmberMoth or WildlifeKind.FrostMoth or WildlifeKind.AshMoth =>
            new Moth(type, position, KindOf(type.Name)!.Value, spawnIn),
        _ => null,
    };

    /// <summary>Throws, naming the model file, unless <paramref name="type"/>'s model has the groups, clips
    /// and events its species plays; does nothing for an entity that is not a wild animal.</summary>
    public static void ValidateContent(EntityType type)
    {
        switch (KindOf(type.Name))
        {
            case WildlifeKind.Deer: Deer.ValidateContent(type); break;
            case WildlifeKind.Boar or WildlifeKind.DireBoar: Boar.ValidateContent(type); break;
            case WildlifeKind.Crow: Crow.ValidateContent(type); break;
            case WildlifeKind.Dragonfly: Dragonfly.ValidateContent(type); break;
            case WildlifeKind.CorpseBloom: CorpseBloom.ValidateContent(type); break;
            case WildlifeKind.Centipede: Centipede.ValidateContent(type); break;
            case WildlifeKind.Cod or WildlifeKind.Salmon or WildlifeKind.Tuna: Fish.ValidateContent(type); break;
            case WildlifeKind.Shark: Shark.ValidateContent(type); break;
            case WildlifeKind.Jellyfish: Jellyfish.ValidateContent(type); break;
            case WildlifeKind.Scorchback: Scorchback.ValidateContent(type); break;
            case WildlifeKind.JungleStalker: JungleStalker.ValidateContent(type); break;
            case WildlifeKind.VenomSpitter: VenomSpitter.ValidateContent(type); break;
            case WildlifeKind.FireSalamander: FireSalamander.ValidateContent(type); break;
            case WildlifeKind.FireWisp: FireWisp.ValidateContent(type); break;
            case WildlifeKind.SkyJellyfish: SkyJellyfish.ValidateContent(type); break;
            case WildlifeKind.Firefly: Firefly.ValidateContent(type); break;
            case WildlifeKind.Butterfly: Butterfly.ValidateContent(type); break;
            case WildlifeKind.Beetle: Beetle.ValidateContent(type); break;
            case WildlifeKind.Frog: Frog.ValidateContent(type); break;
            case WildlifeKind.Crab: Crab.ValidateContent(type); break;
            case WildlifeKind.Moth or WildlifeKind.EmberMoth or WildlifeKind.FrostMoth or WildlifeKind.AshMoth:
                Moth.ValidateContent(type);
                break;
        }
    }

    /// <summary>The body height of the named species (where a spawn puts its center above its feet), or 0
    /// for an entity that is not a wild animal.</summary>
    public static float HeightOf(string name) => KindOf(name) switch
    {
        WildlifeKind.Deer => WildlifeConfig.DeerHeight,
        WildlifeKind.Boar => WildlifeConfig.BoarHeight,
        WildlifeKind.DireBoar => WildlifeConfig.DireBoarHeight,
        WildlifeKind.Crow => WildlifeConfig.CrowHeight,
        WildlifeKind.Dragonfly => WildlifeConfig.DragonflyHeight,
        WildlifeKind.CorpseBloom => WildlifeConfig.BloomHeight,
        WildlifeKind.Centipede => WildlifeConfig.CentipedeBodySize,
        WildlifeKind.Cod or WildlifeKind.Salmon or WildlifeKind.Tuna => Fish.HeightOf(KindOf(name)!.Value),
        WildlifeKind.Shark => WildlifeConfig.SharkHeight,
        WildlifeKind.Jellyfish => WildlifeConfig.JellyfishHeight,
        WildlifeKind.Scorchback => WildlifeConfig.ScorchbackHeight,
        WildlifeKind.JungleStalker => WildlifeConfig.StalkerHeight,
        WildlifeKind.VenomSpitter => WildlifeConfig.SpitterHeight,
        WildlifeKind.FireSalamander => WildlifeConfig.SalamanderHeight,
        WildlifeKind.FireWisp => WildlifeConfig.WispHeight,
        WildlifeKind.SkyJellyfish => WildlifeConfig.SkyJellyHeight,
        WildlifeKind.Firefly => WildlifeConfig.FireflyHeight,
        WildlifeKind.Butterfly => WildlifeConfig.ButterflyHeight,
        WildlifeKind.Beetle => WildlifeConfig.BeetleHeight,
        WildlifeKind.Frog => WildlifeConfig.FrogHeight,
        WildlifeKind.Crab => WildlifeConfig.CrabHeight,
        WildlifeKind.Moth or WildlifeKind.EmberMoth or WildlifeKind.FrostMoth or WildlifeKind.AshMoth =>
            WildlifeConfig.MothHeight,
        _ => 0f,
    };

    /// <summary>Whether <paramref name="kind"/> is a flyer, which spawns in the air over its column.</summary>
    public static bool Flies(WildlifeKind kind) =>
        kind is WildlifeKind.Crow or WildlifeKind.Dragonfly or WildlifeKind.FireWisp or WildlifeKind.SkyJellyfish
            or WildlifeKind.Firefly or WildlifeKind.Butterfly || IsMoth(kind);

    // The four species of the one moth class
    private static bool IsMoth(WildlifeKind kind) => kind is >= WildlifeKind.Moth and <= WildlifeKind.AshMoth;

    /// <summary>Whether <paramref name="kind"/> is a critter (<see cref="FlyingCritter"/>, <see cref="Critter"/>): one
    /// hit point, never noticing anybody, never a champion, spawned in a group.</summary>
    public static bool IsCritter(WildlifeKind kind) =>
        kind is >= WildlifeKind.Firefly and <= WildlifeKind.Frog || IsMoth(kind);

    /// <summary>Whether light draws <paramref name="kind"/> (<see cref="Moth.DrawOf"/>), so its spawner also looks
    /// for it on lit ground near a player (the critter spawner's lamp turn).</summary>
    public static bool IsLightDrawn(WildlifeKind kind) => Moth.DrawOf(kind) != LightDraw.None;

    /// <summary>When <paramref name="kind"/> is about: fireflies, moths and ember moths by night, butterflies and
    /// beetles by day, every other species at any hour.</summary>
    public static CritterHours HoursOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Firefly or WildlifeKind.Moth or WildlifeKind.EmberMoth => CritterHours.Night,
        WildlifeKind.Butterfly or WildlifeKind.Beetle => CritterHours.Day,
        _ => CritterHours.Any,
    };

    /// <summary>How many of <paramref name="kind"/> one spawn places, smallest and largest: a critter's group, one of
    /// anything else.</summary>
    public static (int Min, int Max) GroupOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Firefly => (WildlifeConfig.FireflyGroupMin, WildlifeConfig.FireflyGroupMax),
        WildlifeKind.Butterfly => (WildlifeConfig.ButterflyGroupMin, WildlifeConfig.ButterflyGroupMax),
        WildlifeKind.Beetle => (WildlifeConfig.BeetleGroupMin, WildlifeConfig.BeetleGroupMax),
        WildlifeKind.Frog => (WildlifeConfig.FrogGroupMin, WildlifeConfig.FrogGroupMax),
        WildlifeKind.Moth or WildlifeKind.EmberMoth or WildlifeKind.FrostMoth =>
            (WildlifeConfig.MothGroupMin, WildlifeConfig.MothGroupMax),
        WildlifeKind.AshMoth => (WildlifeConfig.AshMothGroupMin, WildlifeConfig.AshMothGroupMax),
        _ => (1, 1),
    };

    /// <summary>Whether <paramref name="kind"/> is an animal of the sea (<see cref="AquaticAnimal"/>), which spawns
    /// in the water of a column rather than on its ground.</summary>
    public static bool Swims(WildlifeKind kind) => kind is >= WildlifeKind.Cod and <= WildlifeKind.Jellyfish;

    /// <summary>Half the horizontal edge of the named species' body, or 0 for an entity that is not a wild animal.</summary>
    public static float HalfExtentOf(string name) => KindOf(name) switch
    {
        WildlifeKind.Deer => WildlifeConfig.DeerHalfExtent,
        WildlifeKind.Boar => WildlifeConfig.BoarHalfExtent,
        WildlifeKind.DireBoar => WildlifeConfig.DireBoarHalfExtent,
        WildlifeKind.Crow => WildlifeConfig.CrowHalfExtent,
        WildlifeKind.Dragonfly => WildlifeConfig.DragonflyHalfExtent,
        WildlifeKind.CorpseBloom => WildlifeConfig.BloomHalfExtent,
        WildlifeKind.Centipede => WildlifeConfig.CentipedeBodySize * 0.5f,
        WildlifeKind.Cod or WildlifeKind.Salmon or WildlifeKind.Tuna => Fish.HalfExtentOf(KindOf(name)!.Value),
        WildlifeKind.Shark => WildlifeConfig.SharkHalfExtent,
        WildlifeKind.Jellyfish => WildlifeConfig.JellyfishHalfExtent,
        WildlifeKind.Scorchback => WildlifeConfig.ScorchbackHalfExtent,
        WildlifeKind.JungleStalker => WildlifeConfig.StalkerHalfExtent,
        WildlifeKind.VenomSpitter => WildlifeConfig.SpitterHalfExtent,
        WildlifeKind.FireSalamander => WildlifeConfig.SalamanderHalfExtent,
        WildlifeKind.FireWisp => WildlifeConfig.WispHalfExtent,
        WildlifeKind.SkyJellyfish => WildlifeConfig.SkyJellyHalfExtent,
        WildlifeKind.Firefly => WildlifeConfig.FireflyHalfExtent,
        WildlifeKind.Butterfly => WildlifeConfig.ButterflyHalfExtent,
        WildlifeKind.Beetle => WildlifeConfig.BeetleHalfExtent,
        WildlifeKind.Frog => WildlifeConfig.FrogHalfExtent,
        WildlifeKind.Crab => WildlifeConfig.CrabHalfExtent,
        WildlifeKind.Moth or WildlifeKind.EmberMoth or WildlifeKind.FrostMoth or WildlifeKind.AshMoth =>
            WildlifeConfig.MothHalfExtent,
        _ => 0f,
    };
}
