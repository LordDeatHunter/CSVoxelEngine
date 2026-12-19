using System;
using System.Numerics;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Networking;

/// <summary>What a <see cref="NetEntity"/> entry is.</summary>
public enum NetEntityKind : byte
{
    Slime = 1,
    Goblin = 2,
    Drop = 3,
    PrimedTnt = 4,
    FallingBlock = 5,
    Hellbrute = 7,
    Cinderwitch = 8,
    Galeraptor = 9,
    Cloudgolem = 10,
    Sandworm = 11,
    SandwormTarget = 12,
    Skeleton = 13,
    SkeletonKing = 14,
    Shardling = 15,
    Sporeling = 16,
    Magmaborn = 17,

    // The animals of the wild, in WildlifeKind order from Deer on (NetEntity.KindOf)
    Deer = 18,
    Boar = 19,
    DireBoar = 20,
    Crow = 21,
    Dragonfly = 22,
    CorpseBloom = 23,
    Centipede = 24,
    Cod = 25,
    Salmon = 26,
    Tuna = 27,
    Shark = 28,
    Jellyfish = 29,
    Scorchback = 30,
    JungleStalker = 31,
    VenomSpitter = 32,
    FireSalamander = 33,
    FireWisp = 34,
    SkyJellyfish = 35,
    Firefly = 36,
    Butterfly = 37,
    Beetle = 38,
    Frog = 39,
    Crab = 40,
    Moth = 41,
    EmberMoth = 42,
    FrostMoth = 43,
    AshMoth = 44,
    Scarab = 45,
    CinderBeetle = 46,
    DungBeetle = 47,
    Ladybug = 48,
    EmberFly = 49,
    Snail = 50,
    CrystalSnail = 51,
    HermitCrab = 52,
    SkullCrab = 53,
    Mouse = 54,
    Lizard = 55,
    Grasshopper = 56,
    Jerboa = 57,
    DartFrog = 58,
    MountainGoat = 59,
    SnowHare = 60,
    Penguin = 61,
    CaveRat = 62,
    PlagueRat = 63,
    Owl = 64,
    Seagull = 65,
    Parrot = 66,
    Bat = 67,
    CaveBat = 68,
    Hummingbird = 69,
    WindSeed = 70,
    Duck = 71,
    WaterStrider = 72,
    Earthworm = 73,
    Tumbleweed = 74,
    Squirrel = 75,

    // The crawlers sit clear of the animals' run, which grows with every new species
    Spider = 64,
    SpiderBroodmother = 65,
    Scorpion = 66,
    Spiderling = 67,

    // The volcano dungeon's kinds, clear of the crawlers
    CinderKnight = 72,
    Ashcaller = 73,
    MagmaElemental = 75,

    // An airborne projectile: a mob's missile or a player's throw
    Projectile = 76,

    // A goblin camp's leader (CB-12)
    GoblinChieftain = 77,

    // One body segment of a sandworm, sharing its worm's id
    SandwormSegment = 78,

    // A player's cast fishing lure (F-9)
    Lure = 79,
}

/// <summary>
/// One server-authoritative entity in a broadcast snapshot: its kind and stable id, and the state
/// the client renders from. A mob uses <see cref="Health"/>, <see cref="Yaw"/> and
/// <see cref="Velocity"/>, and <see cref="Ammo"/> carries a goblin's ammo or a slime's size
/// (<see cref="Slime.Size"/>; a 0 from an older server reads as the smallest size) or a hell or sky mob's
/// attack count (<c>RealmMob.AttackCount</c>: a client's mirror plays its attack clip whenever the count moves,
/// the count's remainder modulo the kind's attack variants naming the clip, and an older server's 0 never moves it);
/// <see cref="ItemId"/> is a goblin's torches or a skeleton's role and outfit (<c>Skeleton.PackLook</c>) or the Skeleton King's fight phase (1..3, clamped on read, with <c>SkeletonKing.NetWardBit</c> above it while warded;
/// its <see cref="Ammo"/> is its attack count, naming slam, volley and summon by its remainder modulo 3) or a cave mob's
/// depth tier (0..<c>MobConfig.CaveMaxTier</c>, clamped on read, fixed at its spawn; its <see cref="Ammo"/> is its attack
/// count; a spider or scorpion packs the face it clings to above the tier, <c>CrawlerMob.PackStance</c>, and its <see cref="Yaw"/> is its
/// heading's angle on that face) or a wild animal's posture (<c>Animal.Posture</c>: whether a flyer sits on the ground,
/// which a mirror cannot tell from its velocity) or the id of the player a galeraptor carries (0: none); a drop uses
/// <see cref="ItemId"/> and puts its merged stack size (<c>ItemDrop.Count</c>) in <see cref="Health"/>, and a stuck one (a landed javelin) puts what it is stuck in (<c>DropStick</c>) in
/// <see cref="Ammo"/> and the heading of its tip in <see cref="Velocity"/>.
/// A sandworm is a mob entry for its head (<see cref="Position"/>, <see cref="Yaw"/> its heading, <see cref="Velocity"/> the
/// head velocity a client dead-reckons along) whose <see cref="Ammo"/> is its phase (<c>SandwormPhase</c>); each body
/// segment follows as a <see cref="NetEntityKind.SandwormSegment"/> entry with the worm's id, <see cref="Position"/> its
/// center and <see cref="Ammo"/> its chain index (from 1), so every client draws the server's body and drags it on after
/// the head between snapshots. While it digs toward a surfacing point a
/// <see cref="NetEntityKind.SandwormTarget"/> entry with the worm's id follows its head: <see cref="Position"/> the
/// point and <see cref="Health"/> how near it is in thousandths (the sand telegraph).
/// A primed TNT uses <see cref="ItemId"/> (the block that primed), <see cref="Health"/> (the fuse
/// remaining, in milliseconds) and <see cref="Ammo"/> (the whole fuse, in milliseconds); a falling
/// block uses <see cref="ItemId"/> (the block that toppled). A projectile (a mob's missile, a player's throw, the Skeleton
/// King's shrapnel) uses <see cref="ItemId"/> (the item it is drawn as), <see cref="Velocity"/> (which a client flies it on
/// along between snapshots) and <see cref="Ammo"/> (its thrower's player id, 0 for a mob's, so the thrower's own client,
/// which draws its own copy, skips it).
/// A fishing lure uses <see cref="Ammo"/> (its angler's player id), <see cref="ItemId"/> (the bait on its hook, 0 for
/// none), <see cref="Health"/> (<see cref="NetLureFloating"/> and <see cref="NetLureBitten"/>) and <see cref="Velocity"/>.
/// Every entry ends with
/// <see cref="Effects"/>, a mob's active status effects as a bitmask of each effect's
/// <c>StatusEffect.Bit</c> (0 for every other kind); the client drops the bits no loaded effect owns.
/// <see cref="ItemId"/> is a block or item id wide enough for any id; the mob data it carries for a mob kind
/// fits in a byte, but for a crawler's surface in the byte above. GL-free and content-free.
/// </summary>
public readonly record struct NetEntity(NetEntityKind Kind, int Id, Vector3 Position, float Yaw,
    int Health, int Ammo, ushort ItemId, Vector3 Velocity, byte Effects = 0, Saves.PlayerSaveData.ToolData? Instance = null,
    byte Danger = 0, byte Guard = 0)
{
    /// <summary>The flag a <see cref="NetEntityKind.Projectile"/> entry's health field carries for a critical bow shot
    /// (<see cref="Entities.ThrownProjectile.Critical"/>); its yaw field carries the projectile's gravity share (protocol 107).</summary>
    public const int NetProjectileCritical = 1;

    /// <summary>The flag a <see cref="NetEntityKind.Lure"/> entry's health field carries while it floats on water.</summary>
    public const int NetLureFloating = 1;

    /// <summary>The flag a <see cref="NetEntityKind.Lure"/> entry's health field carries while a fish has it.</summary>
    public const int NetLureBitten = 2;

    /// <summary>Whether <paramref name="kind"/> is a mob (a slime, a goblin, a hell, sky, cave or tower mob or a wild
    /// animal), the only kinds the client's mob reconcile spawns; drops, primed TNT and falling blocks are mirrored apart.</summary>
    public static bool IsMob(NetEntityKind kind) =>
        kind is NetEntityKind.Slime or NetEntityKind.Goblin or NetEntityKind.GoblinChieftain or NetEntityKind.Hellbrute or NetEntityKind.Cinderwitch
            or NetEntityKind.Galeraptor or NetEntityKind.Cloudgolem or NetEntityKind.Sandworm or NetEntityKind.Skeleton
            or NetEntityKind.SkeletonKing or NetEntityKind.Shardling or NetEntityKind.Sporeling or NetEntityKind.Magmaborn
            or NetEntityKind.Spider or NetEntityKind.SpiderBroodmother or NetEntityKind.Spiderling or NetEntityKind.Scorpion
            or NetEntityKind.CinderKnight or NetEntityKind.Ashcaller or NetEntityKind.MagmaElemental
        || TryGetWildlife(kind, out _);

    /// <summary>The entry kind of a wild animal of <paramref name="species"/>.</summary>
    public static NetEntityKind KindOf(WildlifeKind species) => (NetEntityKind)((int)NetEntityKind.Deer + (int)species);

    /// <summary>The wild animal an entry <paramref name="kind"/> stands for; false for every other kind.</summary>
    public static bool TryGetWildlife(NetEntityKind kind, out WildlifeKind species)
    {
        var index = (int)kind - (int)NetEntityKind.Deer;
        species = (WildlifeKind)Math.Max(0, index);
        return index >= 0 && index < WildlifeSpecies.Names.Length;
    }
}

/// <summary>One server cell change: world coordinates and the new block id and state.</summary>
public readonly record struct NetCellChange(int X, int Y, int Z, ushort Id, byte State);
