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
    PrimedBlock = 4,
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

    // The animals of the wild, in WildlifeKind order from Deer on (NetEntity.KindOf), from 128 up so the run grows
    // clear of every other kind (room for 128 species)
    Deer = 128,
    Boar = 129,
    DireBoar = 130,
    Crow = 131,
    Dragonfly = 132,
    CorpseBloom = 133,
    Centipede = 134,
    Cod = 135,
    Salmon = 136,
    Tuna = 137,
    Shark = 138,
    Jellyfish = 139,
    Scorchback = 140,
    JungleStalker = 141,
    VenomSpitter = 142,
    FireSalamander = 143,
    FireWisp = 144,
    SkyJellyfish = 145,
    Firefly = 146,
    Butterfly = 147,
    Beetle = 148,
    Frog = 149,
    Crab = 150,
    Moth = 151,
    EmberMoth = 152,
    FrostMoth = 153,
    AshMoth = 154,
    Scarab = 155,
    CinderBeetle = 156,
    DungBeetle = 157,
    Ladybug = 158,
    EmberFly = 159,
    Snail = 160,
    CrystalSnail = 161,
    HermitCrab = 162,
    SkullCrab = 163,
    Mouse = 164,
    Lizard = 165,
    Grasshopper = 166,
    Jerboa = 167,
    DartFrog = 168,
    MountainGoat = 169,
    SnowHare = 170,
    Penguin = 171,
    CaveRat = 172,
    PlagueRat = 173,
    Owl = 174,
    Seagull = 175,
    Parrot = 176,
    Bat = 177,
    CaveBat = 178,
    Hummingbird = 179,
    WindSeed = 180,
    Duck = 181,
    WaterStrider = 182,
    Earthworm = 183,
    Tumbleweed = 184,
    Squirrel = 185,
    Camel = 186,
    Trout = 187,
    Catfish = 188,
    KingCrab = 189,
    Yeti = 190,
    FrostStalker = 191,
    FrostWisp = 192,
    Vulture = 193,
    GiantScarab = 194,
    SkyManta = 195,
    CloudSheep = 196,
    ShrineFox = 197,
    Buffalo = 198,
    Cow = 199,
    GiantWasp = 200,

    /// <summary>The dinosaurs of the underground jungle (protocol 262).</summary>
    Raptor = 201,
    Pterodactyl = 202,
    Triceratops = 203,

    /// <summary>The underground jungle's miniboss (protocol 268).</summary>
    TRex = 204,

    /// <summary>The bears (protocol 272).</summary>
    BrownBear = 205,
    PolarBear = 206,

    /// <summary>The taiga's moose (protocol 273).</summary>
    Moose = 207,

    /// <summary>The bamboo forest's grazer (protocol 274).</summary>
    Panda = 208,

    /// <summary>The savanna's ostrich (protocol 275).</summary>
    Ostrich = 209,

    // The crawlers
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

    // One ground mark of a Magma Elemental's attack, sharing its boss's id (NetMagmaMark)
    MagmaMark = 80,

    // The desert pyramid's undead: its mummies (the item field their entrance and sinking, Mummy.PackNet) and its
    // pharaoh (the item field the players its pool is scaled for, Pharaoh.PackNet)
    Mummy = 81,
    Pharaoh = 82,

    // 83 was the ground mark of a galeraptor's attack, up to protocol 200
    TrainingDummy = 84,

    // The Lost Garden's room mobs
    WokenStatue = 85,
    Thornling = 86,
    SpitterBloom = 87,
    MossBoar = 88,
    DriftSpore = 89,

    // The Lost Garden's bosses (the item field their state, GardenBoss.PackNet; the Old Bloom, which never moves, sends its
    // three hearts' health in the velocity field), and one ground mark of either, sharing its boss's id (NetGardenMark)
    OldBloom = 90,
    AntleredOne = 91,
    GardenMark = 92,

    // The forest ent (the item field its state, GardenBoss.PackNet); its ground marks go as GardenMark entries too
    ForestEnt = 93,

    // A pool of quicksand or venom a sandworm left (not a mob): its center, the seconds it has left in thousandths in the
    // health field and which of the two it is (SandwormPoolKind) in the ammo field
    Quicksand = 94,

    // One mark of a pharaoh's fight, sharing its boss's id (NetPharaohMark)
    PharaohMark = 95,

    // A thrown explosive with its fuse lit (Entities.LitStick)
    LitStick = 96,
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
/// count; the Magma Elemental puts its fight state there instead, <c>MagmaElemental.PackNet</c>, and each of its live
/// ground marks follows it as a <see cref="NetEntityKind.MagmaMark"/> entry with its id, <see cref="NetMagmaMark"/>; a spider or scorpion packs the face it clings to above the tier, <c>CrawlerMob.PackStance</c>, and its <see cref="Yaw"/> is its
/// heading's angle on that face) or a wild animal's posture (<c>Animal.Posture</c>: whether a flyer sits on the ground,
/// which a mirror cannot tell from its velocity) or a galeraptor's phase (<c>Galeraptor.PackNet</c>) or a Lost Garden
/// mob's hiding and pose (<c>GardenMob.PackNet</c>: a bloom's face, shut petals and pitch, a boar's stance); a drop uses
/// <see cref="ItemId"/> and puts its merged stack size (<c>ItemDrop.Count</c>) in <see cref="Health"/>, and a stuck one (a landed javelin) puts what it is stuck in (<c>DropStick</c>) in
/// <see cref="Ammo"/> and the heading of its tip in <see cref="Velocity"/>.
/// A sandworm is a mob entry for its head (<see cref="Position"/>, <see cref="Yaw"/> its heading, <see cref="Velocity"/> the
/// head velocity a client dead-reckons along) whose <see cref="Ammo"/> is its phase (<c>SandwormPhase</c>) and
/// <see cref="ItemId"/> its last blow (<c>Sandworm.PackBlow</c>: the segment struck and a count); each body
/// segment follows as a <see cref="NetEntityKind.SandwormSegment"/> entry with the worm's id, <see cref="Position"/> its
/// center and <see cref="Ammo"/> its chain index (from 1), so every client draws the server's body and drags it on after
/// the head between snapshots. While it digs toward a surfacing point, and through every set piece, a
/// <see cref="NetEntityKind.SandwormTarget"/> entry with the worm's id follows its head: <see cref="Position"/> the
/// point, <see cref="Yaw"/> the yaw a set piece is laid out by (a ridge's line, a ring's gap), <see cref="Health"/> how
/// near the blow is in thousandths (the sand telegraph) and <see cref="Velocity"/> how far from there the point a standing
/// worm lobs its venom at is.
/// A garden boss puts its state in <see cref="ItemId"/> (<c>GardenBoss.PackNet</c>) and each of its live ground marks
/// follows it as a <see cref="NetEntityKind.GardenMark"/> entry with its id (<see cref="NetGardenMark"/>); the Old Bloom,
/// rooted for life, puts its three hearts' health in <see cref="Velocity"/> (<c>GardenBoss.NetVector</c>).
/// A training dummy, whose pool is always full, puts the number on its sign in tenths in <see cref="Health"/>, all the
/// damage it ever took in <see cref="Ammo"/> (a client floats the difference between two snapshots) and its newest push in
/// <see cref="ItemId"/> (<c>TrainingDummy.NetSway</c>).
/// A primed block uses <see cref="ItemId"/> (the block that primed), <see cref="Health"/> (the fuse
/// remaining, in milliseconds), <see cref="Ammo"/> (the whole fuse, in milliseconds) and <see cref="Yaw"/> (how far its blast
/// reaches, by which a client knows how full a barrel is); a lit stick uses
/// <see cref="ItemId"/>, <see cref="Velocity"/>, <see cref="Health"/> (its fuse, in milliseconds) and <see cref="Ammo"/> (its
/// thrower's player id, 0 for nobody's, so that player's client takes it for the one it threw); a falling
/// block uses <see cref="ItemId"/> (the block that toppled). A projectile (a mob's missile, a player's throw, the Skeleton
/// King's shrapnel) uses <see cref="ItemId"/> (the item it is drawn as), <see cref="Velocity"/> (which a client flies it on
/// along between snapshots), <see cref="Health"/> (<see cref="PackShot"/>) and <see cref="Ammo"/> (its thrower's
/// player id, 0 for a mob's, so the thrower's own client,
/// which draws its own copy, skips it).
/// A fishing lure uses <see cref="Ammo"/> (its angler's player id), <see cref="ItemId"/> (the bait on its hook, 0 for
/// none), <see cref="Health"/> (<see cref="NetLureFloating"/> and <see cref="NetLureBitten"/>) and <see cref="Velocity"/>.
/// Every entry ends with
/// <see cref="Effects"/>, a mob's active status effects as a bitmask of each effect's
/// <c>StatusEffect.Bit</c> (0 for every other kind); the client drops the bits no loaded effect owns.
/// <see cref="ItemId"/> is a block or item id wide enough for any id; the mob data it carries for a mob kind
/// fits in a byte, but for a crawler's surface in the byte above and a garden mob's pose. GL-free and content-free.
/// </summary>
public readonly record struct NetEntity(NetEntityKind Kind, int Id, Vector3 Position, float Yaw,
    int Health, int Ammo, ushort ItemId, Vector3 Velocity, uint Effects = 0, Saves.PlayerSaveData.ToolData? Instance = null,
    byte Danger = 0, byte Guard = 0, NetBond Bond = default)
{
    /// <summary>The flag a <see cref="NetEntityKind.Projectile"/> entry's health field carries for a critical bow shot
    /// (<see cref="Entities.ThrownProjectile.Critical"/>); its yaw field carries the projectile's gravity share (protocol 107).</summary>
    public const int NetProjectileCritical = 1;

    // The byte of a projectile entry's health field, above its flags, that carries the draw it was shot at
    private const int NetDrawShift = 8;

    /// <summary>A <see cref="NetEntityKind.Projectile"/> entry's health field: the critical flag and, in the byte above, the
    /// draw (0..1) of the bow that shot it (protocol 216). A shot that was drawn at all never rounds to an undrawn one, nor
    /// one short of the full draw to a full one.</summary>
    public static int PackShot(bool critical, float draw)
    {
        var steps = draw switch
        {
            <= 0f => 0,
            >= 1f => byte.MaxValue,
            _ => Math.Clamp((int)MathF.Round(draw * byte.MaxValue), 1, byte.MaxValue - 1),
        };
        return (critical ? NetProjectileCritical : 0) | steps << NetDrawShift;
    }

    /// <summary>The draw a projectile entry's <paramref name="health"/> field carries (<see cref="PackShot"/>), 0..1.</summary>
    public static float DrawOf(int health) => (health >> NetDrawShift & byte.MaxValue) / (float)byte.MaxValue;

    /// <summary>The flag a <see cref="NetEntityKind.Lure"/> entry's health field carries while it floats on water.</summary>
    public const int NetLureFloating = 1;

    /// <summary>The flag a <see cref="NetEntityKind.Lure"/> entry's health field carries while a fish has it.</summary>
    public const int NetLureBitten = 2;

    /// <summary>Steps of a training dummy's number per point in <see cref="Health"/>, and the most it carries.</summary>
    public const float DpsSteps = 10f;
    public const float DpsMax = 1e8f;

    /// <summary>Whether <paramref name="kind"/> is a mob (a slime, a goblin, a hell, sky, cave or tower mob or a wild
    /// animal), the only kinds the client's mob reconcile spawns; drops, falling blocks and whatever burns a fuse are mirrored apart.</summary>
    public static bool IsMob(NetEntityKind kind) =>
        kind is NetEntityKind.Slime or NetEntityKind.Goblin or NetEntityKind.GoblinChieftain or NetEntityKind.Hellbrute or NetEntityKind.Cinderwitch
            or NetEntityKind.Galeraptor or NetEntityKind.Cloudgolem or NetEntityKind.Sandworm or NetEntityKind.Skeleton
            or NetEntityKind.SkeletonKing or NetEntityKind.Shardling or NetEntityKind.Sporeling or NetEntityKind.Magmaborn
            or NetEntityKind.Spider or NetEntityKind.SpiderBroodmother or NetEntityKind.Spiderling or NetEntityKind.Scorpion
            or NetEntityKind.CinderKnight or NetEntityKind.Ashcaller or NetEntityKind.MagmaElemental
            or NetEntityKind.Mummy or NetEntityKind.Pharaoh or NetEntityKind.TrainingDummy
            or NetEntityKind.WokenStatue or NetEntityKind.Thornling or NetEntityKind.SpitterBloom
            or NetEntityKind.MossBoar or NetEntityKind.DriftSpore
            or NetEntityKind.OldBloom or NetEntityKind.AntleredOne or NetEntityKind.ForestEnt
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

/// <summary>One server cell change: world coordinates, the new block id and state, and whether it is a site-locked block a
/// player placed (<see cref="Chunks.ChunkManager.IsPlacedSiteLocked"/>), which the site's lock does not hold, and whether
/// what stood there was broken, so a client shows it falling apart (<see cref="Particles.Crumble.BlockCrumbles"/>).</summary>
public readonly record struct NetCellChange(int X, int Y, int Z, ushort Id, byte State, bool Placed = false,
    bool Broken = false);

/// <summary>A wild animal entry's tame bond (protocols 147, 158, 184): its <see cref="Entities.Taming.TameBond.NetFlags"/> (0
/// while it is wild, with <see cref="Entities.Taming.TameBond.ExhaustedBit"/> for a mount out of breath), the connected
/// player id of its owner (0 when the owner is offline), how many saddles it wears, the rider of each seat (front first,
/// 0 for an empty seat), its stamina as a share of its pool, its owner's name, online or not (empty for anybody's),
/// which tells a client whether its own group may ride it, and the milk it has left as a share of what it holds (protocol
/// 228; 1 for a kind that gives none) and what the chests it carries are called (protocol 262,
/// <see cref="Entities.Taming.TameBond.ChestId"/>; 0 without any). A client finds the mount it rides itself, and the one
/// each other player rides, from these.</summary>
public readonly record struct NetBond(byte Flags, int OwnerId, byte Saddles, int[]? Riders, float Stamina,
    string? OwnerName = null, float Milk = 1f, int ChestId = 0)
{
    /// <summary>The rider of <paramref name="seat"/>, 0 for nobody.</summary>
    public int RiderAt(int seat) => Riders != null && seat >= 0 && seat < Riders.Length ? Riders[seat] : 0;

    /// <summary>The front (steering) rider, 0 for nobody.</summary>
    public int RiderId => RiderAt(0);
}
