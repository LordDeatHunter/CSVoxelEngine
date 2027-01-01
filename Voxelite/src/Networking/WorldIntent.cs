using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Player.Dodge;

namespace VoxelEngine.Networking;

/// <summary>What a <see cref="WorldIntent"/> asks the server to do.</summary>
public enum NetIntentKind : byte
{
    /// <summary>Left-click began mining a cell (or switched target or held item): the server
    /// starts that player's mining progress.</summary>
    BreakStart = 1,

    /// <summary>The client's mining reached the cell's hardness: the server breaks it only when its
    /// own progress, paced by the held item, got there too (creative breaks at once).</summary>
    BreakComplete = 2,

    /// <summary>Right-click placed the selected block against a face.</summary>
    Place = 3,

    /// <summary>Right-click was claimed by a station or by the held item's own use: the server runs
    /// the same right-click chain for the player.</summary>
    Use = 4,

    /// <summary>A charged throw was released.</summary>
    Throw = 5,

    /// <summary>A punch or a slice swing landed its hit.</summary>
    Attack = 6,

    /// <summary>A dead player asks to come back: the only intent the server accepts from a dead
    /// player, and the only one it refuses from a living one. It carries no cell.</summary>
    Respawn = 7,

    /// <summary>Right-click with a staff in hand casts its selected spell slot. The intent carries
    /// the slot and edits no cell.</summary>
    Cast = 8,

    /// <summary>One hammer hit on the anvil cell the intent names: the server judges the hammer in hand and its own
    /// per-anvil hit gap, and edits no cell.</summary>
    Hammer = 9,

    /// <summary>A waystone trip to the discovered waystone at the cell the intent names, from the one the player stands
    /// at (the one it last activated): the server judges reach, discovery, the lost flag and the mana, then moves the
    /// player there once the destination has loaded. Edits no cell.</summary>
    Waystone = 10,

    /// <summary>A pick from an anvil's recipe list: the recipe making <see cref="WorldIntent.Recipe"/> is to be hammered
    /// out of the metal stacked on the anvil cell the intent names (the <see cref="Hammer"/> hits forge it). The server
    /// judges the hammer in hand, its own ray on the cell and the stack. Edits no cell.</summary>
    Forge = 11,

    /// <summary>A left-click blow on the tree stump cell the intent names: the server judges reach and the stump's log and
    /// wobbles it (an axe in hand splits it). Edits no cell.</summary>
    StumpHit = 12,

    /// <summary>A pick from a smeltery's metal list: <see cref="WorldIntent.Material"/> is the metal its faucets pour
    /// (0 clears the pick), the smeltery the one holding the cell the intent names. The server judges an empty hand and
    /// its own ray on the cell. Edits no cell.</summary>
    SelectMetal = 13,

    /// <summary>The player's body just started a dodge (<see cref="Player.Dodge.PlayerDodge"/>) toward
    /// <see cref="WorldIntent.Dodge"/>: the server starts that player's own dodge clock, through which no blow lands
    /// on them, at its own pace (its cooldown), and shows the others the slide. Edits no cell (protocol 92).</summary>
    Dodge = 14,

    /// <summary>The player stopped mining the cell the intent names before it broke, having dealt
    /// <see cref="WorldIntent.Charge"/> damage to it in all: the server ends that player's mining progress (and the
    /// swing it shows the others) and, on a natural tree's wood, keeps the damage its own clock allows as the cell's
    /// chop damage. Edits no cell (protocol 96).</summary>
    BreakAbort = 15,

    /// <summary>The player began a timed use's wind-up (<see cref="Items.Item.UseSeconds"/>, a firestarter's strike or a
    /// bandage) in the hand <see cref="WorldIntent.Slot"/> names (1 the offhand): purely cosmetic, the server only shows
    /// the others the pose; the use itself comes as its own <see cref="Use"/>. Edits no cell (protocol 98).</summary>
    UseCharge = 16,

    /// <summary>The player raised a blade for a heavy blow (<see cref="WorldIntent.Slot"/> 0) or lowered it without
    /// bringing it down (1): the server shows the others the raised blade and times the charge from it
    /// (<see cref="ServerSide.BladeCharge"/>); the blow itself comes as its own <see cref="Attack"/>. A whip is wound up and
    /// lowered with the same two, and its lash let go with <see cref="WorldIntent.Slot"/> 2
    /// (<see cref="Whips.WhipClock"/>). Edits no cell (protocol 104, the lash 252).</summary>
    HeavyCharge = 17,

    /// <summary>A bow's draw was let go in the hand <see cref="WorldIntent.Slot"/> names (1 the offhand) at
    /// <see cref="WorldIntent.Charge"/>: the server shoots that player's bow (<see cref="Interaction.ThrowAction.ShootFor"/>)
    /// when the charge fires, and shows the others the release either way (0 lowers the draw unshot). Edits no cell
    /// (protocol 107).</summary>
    Shoot = 18,

    /// <summary>A scythe's sweep has landed: the harvest round the cell the intent names is to be cut
    /// (<see cref="Interaction.Players.PlayerActions.ReapFor"/>). The server judges the scythe in hand, the swing it owes a harvest for (a
    /// <see cref="NetAttackKind.ScytheReap"/> attack, one harvest each) and the cell's reach; the cells
    /// it cuts reach every client as ordinary cell changes (protocol 110).</summary>
    Reap = 19,

    /// <summary>A change on the wrench's side configuration of the pipe or machine at the cell the intent names: side
    /// <see cref="WorldIntent.Slot"/> takes the role in the low bits of <see cref="WorldIntent.Material"/>
    /// (<see cref="Simulation.Logistics.SideRole"/>), and a pipe's side connects unless bit 2 is set. The server judges the
    /// wrench in hand and the reach; a pipe's connection reaches every client as a cell change, the roles on the station
    /// snapshot (protocol 115).</summary>
    SideConfig = 20,

    /// <summary>The player's body just took its worn gear's air jump (<see cref="Player.PlayerPhysics.AirJumpCount"/>):
    /// purely cosmetic, the server only shows the others the poof when that player's gear grants one. Edits no cell
    /// (protocol 118).</summary>
    AirJump = 21,

    /// <summary>The wrench's recipe pick on the machine at the cell the intent names: <see cref="WorldIntent.Slot"/> is an
    /// index into its kind's <see cref="Simulation.Power.MachineRecipes.For"/>, or -1 for auto. The server judges the
    /// wrench in hand and the reach; the pick reaches every client on the station snapshot (protocol 131).</summary>
    PickRecipe = 22,

    /// <summary>A fishing rod's cast at <see cref="WorldIntent.Charge"/> (0..1) from the eye along the aim: the server throws
    /// the lure (<see cref="Simulation.Fishing.FishingManager.Cast"/>).</summary>
    FishCast = 23,

    /// <summary>Reels the player's cast lure back in (refused while a fish is on the hook).</summary>
    FishReel = 24,

    /// <summary>The reel minigame's buttons: <see cref="WorldIntent.Slot"/> bit 0 holds left, bit 1 right. Sent on every
    /// change while a fish is on the hook; the server's minigame reads the last one.</summary>
    FishInput = 25,

    /// <summary>The bait menu's pick: <see cref="WorldIntent.Recipe"/> is the bait item put on the selected rod's hook, or 0
    /// to take it off (<see cref="Simulation.Fishing.RodBaiting.Apply"/>).</summary>
    FishBait = 26,

    /// <summary>The use (right) button was let go after a hold that raised a <see cref="Use"/>: the server drops that
    /// player's <see cref="Player.PlayerContext.UseHeld"/>, which pauses a crucible's pour into a mold (protocol 138).
    /// Carries nothing beyond the eye and aim and edits no cell.</summary>
    UseRelease = 27,

    /// <summary>The rider gets off its mount (protocol 147): the server unseats it and stands it on a free spot beside
    /// the mount (<see cref="Player.Riding.Rides.Dismount"/>). Carries nothing beyond the eye and aim; edits no cell.</summary>
    Dismount = 28,

    /// <summary>The player began holding the Codex Arcana on a thing (protocol 153, like the two after it):
    /// <see cref="WorldIntent.Slot"/> is its <see cref="Magic.Book.ScanTargetKind"/>, a block's cell is named, a moment
    /// is <see cref="WorldIntent.Recipe"/> (its place in <see cref="Magic.Book.Moments.Order"/>) and a mob is whatever
    /// the server's own ray finds. The server judges the book in hand, reach and sight (or the moment) and starts its own
    /// clock for the hold; the others see the scanning pose. Edits no cell.</summary>
    ScanStart = 29,

    /// <summary>The hold completed on the thing named as in <see cref="ScanStart"/>; an inventory item studied through
    /// the book's menu (<see cref="WorldIntent.Recipe"/>, its id) needs no hold. The server judges it again, with the
    /// hold's length on its own clock, and its study answers; the player's <see cref="NetMessage.ArcanaStudy"/> follows
    /// either way. Nothing is spent. Edits no cell.</summary>
    ScanComplete = 30,

    /// <summary>The hold was let go or the look left: the server drops its clock and the others see the book lowered.
    /// Carries nothing beyond the eye and aim.</summary>
    ScanCancel = 31,

    /// <summary>The cast button went down on the staff's <see cref="WorldIntent.Slot"/>, which holds a spell that can be
    /// charged (protocol 164, like the next): the server starts its own clock for the hold and the others see the orbs
    /// circle the staff's tip. Spends nothing. Edits no cell.</summary>
    ChargeStart = 32,

    /// <summary>The button was let go on the slot being charged: the server casts it at the charge its own clock made
    /// of the hold (a tap is the plain cast), by the rules of a <see cref="Cast"/>. A release with no charge held
    /// (it was broken by a blow, a slot change or a death) casts nothing.</summary>
    ChargeRelease = 33,

    /// <summary>A left-click on the railway: a blow on a cart (Railway.RailClicks.TryStrike) or one on the track
    /// (Railway.RailwaySystem.HitTrack), sent for every blow while the button is held. Carries the cart's or the span's id
    /// (<see cref="Slot"/>), which it is (<see cref="Material"/>: 0 a cart, 1 a span) and, on a span, how far along it the
    /// blow lands (<see cref="Charge"/>).</summary>
    RailStrike = 34,

    /// <summary>A cart rider's keys changed: its push and its pick at the next switch (<see cref="Material"/>, packed
    /// Railway.Carts.CartInput) and the way it looks (the aim).</summary>
    RailSteer = 35,

    /// <summary>The wheel turned the end of track the player places next (Railway.RailClicks.Turn): the steps past the
    /// heading its aim gives (<see cref="Slot"/>, 0..15). Protocol 173. Edits no cell.</summary>
    RailTurn = 36,

    /// <summary>A striking grappling hook met a mob on the client's screen (protocol 192): the server deals the blow to
    /// the first mob on the line from the hand along the aim (<c>Player.Grapple.HookStrikes</c>), at its own pace.
    /// Carries nothing beyond the eye and aim. Edits no cell.</summary>
    HookStrike = 37,

    /// <summary>The player leaves the scene it watches early (protocol 193, <see cref="NetMessage.Scene"/>): the only
    /// intent beside a letting go the server takes from a player in a scene, and one it refuses from anybody else. Carries
    /// nothing beyond the eye and aim. Edits no cell.</summary>
    SceneSkip = 38,

    /// <summary>A creative player right-clicked the [M] map (protocol 201): the server puts it over the named block column
    /// at the height it is at (<see cref="Player.MapTeleport"/>), as its <c>/tp</c> would, and refuses anybody not in
    /// creative. Carries the column as a cell whose height is not read. Edits no cell.</summary>
    MapTeleport = 39,

    /// <summary>A press on the screen of the orb table at the cell the intent names (protocol 207): a
    /// <see cref="Interaction.OrbTableMove"/> (<see cref="WorldIntent.TableMove"/>). The server judges the reach and the block
    /// and applies it (<see cref="Interaction.OrbTableInteraction.Apply"/>); the table reaches every client on the station
    /// snapshot, the orbs moved by the inventory snapshot. Edits no cell.</summary>
    OrbTable = 40,

    /// <summary>A click on a tool in a crafting station's window (protocol 238): takes the tool of one upgrade off the
    /// station at the cell the intent names, either half, into the inventory. The server judges the reach, the room and
    /// that the tool is still there (<see cref="Interaction.Upgrades.StationUpgradeInteraction.TryTake"/>); nothing is
    /// predicted, so the cells reach every client as any change does and the tool by the inventory snapshot.</summary>
    TakeStationTool = 41,

    /// <summary>A click with a wire in hand on the second connector (protocol 243): hang a wire from the connector in the
    /// intent's cell to the one its <see cref="WorldIntent.Normal"/> many cells on, of the item it names
    /// (<see cref="WorldIntent.Recipe"/>). The server judges the way, the reach and the pack
    /// (<see cref="Electricity.ElectricitySystem.Hang"/>); nothing is predicted. Edits no cell.</summary>
    WireHang = 42,

    /// <summary>A click with a wirecutter on a wire (protocol 243): take it down, its id in
    /// <see cref="WorldIntent.Slot"/> (<see cref="Electricity.ElectricitySystem.Cut"/>). Edits no cell.</summary>
    WireCut = 43,

    /// <summary>The front rider of a mount that rams (<see cref="Entities.Wildlife.Animal.CanRam"/>) asks it to: the server
    /// starts the ram and deals its blows. Carries nothing beyond the eye and aim; edits no cell.</summary>
    MountRam = 44,

    /// <summary>The player set down the ghost of a big machine (protocol 278): begin its building site against the face of
    /// the cell the intent names, for the block it names (<see cref="WorldIntent.Recipe"/>). The server judges the aim and
    /// the room as for a placement (<see cref="Simulation.Building.SiteInteraction.TryPlace"/>); nothing is predicted and
    /// nothing is spent.</summary>
    PlaceSite = 45,
}

/// <summary>Which left-click attack an <see cref="NetIntentKind.Attack"/> intent carries (see
/// <see cref="NetAttacks"/> for what each maps to).</summary>
public enum NetAttackKind : byte
{
    Punch = 0,
    Slice = 1,
    /// <summary>The buffered return swing of a slice combo, at half power.</summary>
    SliceReturn = 2,
    /// <summary>The sword chain's opening cut (<see cref="Interaction.SwordSwing.Cut"/>).</summary>
    SwordCut = 3,
    /// <summary>The sword chain's rising back cut (<see cref="Interaction.SwordSwing.BackCut"/>).</summary>
    SwordBackCut = 4,
    /// <summary>The sword chain's overhead chop (<see cref="Interaction.SwordSwing.Chop"/>).</summary>
    SwordChop = 5,
    /// <summary>A sword's charged heavy blow (<see cref="Interaction.SwordSwing.Heavy"/>); only a sword with a heavy
    /// attack makes it. The intent carries the share of a full charge it was let go with
    /// (<see cref="WorldIntent.Charge"/>), which the server caps by its own clock.</summary>
    SwordHeavy = 6,
    /// <summary>A scythe's one sweep (<see cref="Interaction.SwordSwing.ScytheReap"/>); only a scythe makes it.</summary>
    ScytheReap = 7,
    /// <summary>A whip's lash landing (<see cref="Whips.WhipAttack"/>); only a whip makes it, and only one the player was seen
    /// to wind up and let go (<see cref="Whips.WhipClock"/>; protocol 252).</summary>
    WhipLash = 8,
}

/// <summary>
/// One world intent a multiplayer client sends (<see cref="NetMessage.WorldIntent"/>): what the
/// player did, never its result. Every intent carries the eye and the unit aim it was made from;
/// the server checks the eye against the player's authoritative position and replays the action
/// for that player with the singleplayer rules (<see cref="World"/> through a
/// <see cref="PlayerContext"/>). Which fields a kind reads:
/// <list type="bullet">
/// <item><see cref="NetIntentKind.BreakStart"/> / <see cref="NetIntentKind.BreakComplete"/>: the
/// targeted cell.</item>
/// <item><see cref="NetIntentKind.Place"/>: the hit cell and the face normal placed against.</item>
/// <item><see cref="NetIntentKind.Use"/>: the cell the client aimed at, when it aimed at one
/// (<see cref="HasCell"/>); only used to scope the correction the server sends back.</item>
/// <item><see cref="NetIntentKind.Throw"/>: the charge, 0..1.</item>
/// <item><see cref="NetIntentKind.Attack"/>: the attack kind, and for a heavy blow or a whip's lash its charge, 0..1.</item>
/// <item><see cref="NetIntentKind.Respawn"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.Cast"/>: the staff's spell slot (<see cref="Slot"/>) and whether it is cast on the
/// caster (<see cref="Material"/> 1, <see cref="OnSelf"/>).</item>
/// <item><see cref="NetIntentKind.Hammer"/>: the cell of the anvil, or of the block a tool works by stages.</item>
/// <item><see cref="NetIntentKind.Waystone"/>: the destination waystone's cell.</item>
/// <item><see cref="NetIntentKind.Forge"/>: the anvil's cell and the forge recipe's result id (<see cref="Recipe"/>).</item>
/// <item><see cref="NetIntentKind.SelectMetal"/>: a smeltery cell and the picked molten material (<see cref="Material"/>).</item>
/// <item><see cref="NetIntentKind.Dodge"/>: the dodge's direction (<see cref="Dodge"/>).</item>
/// <item><see cref="NetIntentKind.BreakAbort"/>: the mined cell and the damage dealt to it in all (<see cref="Charge"/>).</item>
/// <item><see cref="NetIntentKind.UseCharge"/>: the hand (<see cref="Slot"/>, 1 the offhand).</item>
/// <item><see cref="NetIntentKind.Shoot"/>: the draw's charge, 0..1, and the hand (<see cref="Slot"/>).</item>
/// <item><see cref="NetIntentKind.Reap"/>: the cell the scythe's harvest is centered on.</item>
/// <item><see cref="NetIntentKind.SideConfig"/>: the pipe's or machine's cell, the side (<see cref="Slot"/>), the role
/// and connection (<see cref="Material"/>) and the station port, plus one (<see cref="Recipe"/>, 0 auto).</item>
/// <item><see cref="NetIntentKind.AirJump"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.PickRecipe"/>: the machine's cell and the recipe's index (<see cref="Slot"/>, -1 auto).</item>
/// <item><see cref="NetIntentKind.UseRelease"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.Dismount"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.ScanStart"/> / <see cref="NetIntentKind.ScanComplete"/>: the target's kind
/// (<see cref="Slot"/>), a block's cell, a moment's index or an item's id (<see cref="Recipe"/>).</item>
/// <item><see cref="NetIntentKind.ScanCancel"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.ChargeStart"/> / <see cref="NetIntentKind.ChargeRelease"/>: the staff's spell slot
/// (<see cref="Slot"/>).</item>
/// <item><see cref="NetIntentKind.RailStrike"/>: the cart's or span's id (<see cref="Slot"/>), which
/// (<see cref="Material"/>) and the blow's distance along the span (<see cref="Charge"/>).</item>
/// <item><see cref="NetIntentKind.RailSteer"/>: the packed cart input (<see cref="Material"/>).</item>
/// <item><see cref="NetIntentKind.RailTurn"/>: the steps the next end of track is turned by (<see cref="Slot"/>).</item>
/// <item><see cref="NetIntentKind.HookStrike"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.SceneSkip"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.MapTeleport"/>: the column to go to, as a cell (its height is not read).</item>
/// <item><see cref="NetIntentKind.OrbTable"/>: the table's cell and the move (<see cref="TableMove"/>): its action
/// (<see cref="Material"/>), orb item (<see cref="Recipe"/>) and value (<see cref="Slot"/>).</item>
/// <item><see cref="NetIntentKind.TakeStationTool"/>: the station's cell and the upgrade's row (<see cref="Slot"/>).</item>
/// <item><see cref="NetIntentKind.WireHang"/>: the first connector's cell, the cells from it to the second
/// (<see cref="Normal"/>) and the wire item (<see cref="Recipe"/>).</item>
/// <item><see cref="NetIntentKind.WireCut"/>: the wire's id (<see cref="Slot"/>).</item>
/// <item><see cref="NetIntentKind.MountRam"/>: nothing beyond the eye and aim.</item>
/// <item><see cref="NetIntentKind.PlaceSite"/>: the hit cell, the face normal and the machine's block id
/// (<see cref="Recipe"/>).</item>
/// </list>
/// GL-free and content-free.
/// </summary>
public readonly record struct WorldIntent(
    NetIntentKind Kind,
    Vector3 Eye,
    Vector3 Direction,
    int X = 0,
    int Y = 0,
    int Z = 0,
    bool HasCell = false,
    sbyte NormalX = 0,
    sbyte NormalY = 0,
    sbyte NormalZ = 0,
    float Charge = 0f,
    NetAttackKind Attack = NetAttackKind.Punch,
    int Slot = 0,
    ushort Recipe = 0,
    byte Material = 0,
    DodgeDirection Dodge = DodgeDirection.Left)
{
    /// <summary>The cell the intent names, as a floored world position.</summary>
    public Vector3 Cell => new(X, Y, Z);

    /// <summary>The face normal a placement names, or the cells between the two connectors of a wire.</summary>
    public Vector3 Normal => new(NormalX, NormalY, NormalZ);

    /// <summary>Whether the intent can change cells, so the server answers it with the cells'
    /// authoritative state.</summary>
    public bool EditsCells => Kind is NetIntentKind.BreakComplete or NetIntentKind.Place or NetIntentKind.Use
        or NetIntentKind.SideConfig or NetIntentKind.PlaceSite;

    /// <summary>Whether the client's prediction of the intent changes its inventory, or the intent itself does, so the
    /// server answers it with an inventory snapshot.</summary>
    public bool PredictsInventory =>
        Kind is NetIntentKind.Place or NetIntentKind.Use or NetIntentKind.Throw or NetIntentKind.Forge
            or NetIntentKind.Shoot or NetIntentKind.FishBait or NetIntentKind.OrbTable
            or NetIntentKind.TakeStationTool or NetIntentKind.WireHang or NetIntentKind.WireCut;

    /// <summary>Whether the intent may only be sent at the edit rate
    /// (<see cref="NetworkConfig.NetEditIntentsPerSecond"/>). A cast draws one edit token too, as a
    /// spam cap; its gameplay pace is the caster's own <see cref="Magic.CastPacing"/>.</summary>
    public bool IsRateLimited =>
        Kind is NetIntentKind.BreakComplete or NetIntentKind.Place or NetIntentKind.Use or NetIntentKind.Throw
            or NetIntentKind.Cast or NetIntentKind.Hammer or NetIntentKind.Waystone or NetIntentKind.Forge
            or NetIntentKind.StumpHit or NetIntentKind.SelectMetal or NetIntentKind.UseCharge or NetIntentKind.HeavyCharge
            or NetIntentKind.Shoot or NetIntentKind.SideConfig or NetIntentKind.AirJump or NetIntentKind.PickRecipe
            or NetIntentKind.FishCast or NetIntentKind.FishReel or NetIntentKind.FishBait
            or NetIntentKind.ScanComplete or NetIntentKind.ChargeRelease
            or NetIntentKind.RailStrike or NetIntentKind.MapTeleport or NetIntentKind.OrbTable
            or NetIntentKind.TakeStationTool or NetIntentKind.WireHang or NetIntentKind.WireCut
            or NetIntentKind.MountRam or NetIntentKind.PlaceSite;

    public static WorldIntent BreakStart(Vector3 eye, Vector3 direction, Vector3 cell) =>
        new(NetIntentKind.BreakStart, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true);

    public static WorldIntent BreakComplete(Vector3 eye, Vector3 direction, Vector3 cell) =>
        new(NetIntentKind.BreakComplete, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true);

    public static WorldIntent BreakAbort(Vector3 eye, Vector3 direction, Vector3 cell, float damage) =>
        new(NetIntentKind.BreakAbort, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true, Charge: damage);

    public static WorldIntent UseCharge(Vector3 eye, Vector3 direction, bool offhand) =>
        new(NetIntentKind.UseCharge, eye, direction, Slot: offhand ? 1 : 0);

    public static WorldIntent HeavyCharge(Vector3 eye, Vector3 direction, bool lowered) =>
        new(NetIntentKind.HeavyCharge, eye, direction, Slot: lowered ? 1 : 0);

    /// <summary>What <see cref="Slot"/> says of a <see cref="NetIntentKind.HeavyCharge"/> that lets a wound-up whip's lash
    /// go.</summary>
    public const int LetGoSlot = 2;

    /// <summary>The wound-up whip's lash was let go: it lands as its own <see cref="AttackWith"/> once it has rolled
    /// out.</summary>
    public static WorldIntent WhipLetGo(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.HeavyCharge, eye, direction, Slot: LetGoSlot);

    public static WorldIntent Place(Vector3 eye, Vector3 direction, Vector3 cell, Vector3 normal) =>
        new(NetIntentKind.Place, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true,
            NormalX: (sbyte)normal.X, NormalY: (sbyte)normal.Y, NormalZ: (sbyte)normal.Z);

    /// <summary>A building site for the machine <paramref name="builds"/>, against a face as in <see cref="Place"/>.</summary>
    public static WorldIntent PlaceSite(Vector3 eye, Vector3 direction, Vector3 cell, Vector3 normal, ushort builds) =>
        Place(eye, direction, cell, normal) with { Kind = NetIntentKind.PlaceSite, Recipe = builds };

    public static WorldIntent Use(Vector3 eye, Vector3 direction, Vector3? cell) =>
        cell is { } c
            ? new(NetIntentKind.Use, eye, direction, (int)c.X, (int)c.Y, (int)c.Z, HasCell: true)
            : new(NetIntentKind.Use, eye, direction);

    public static WorldIntent UseRelease(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.UseRelease, eye, direction);

    public static WorldIntent Dismount(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.Dismount, eye, direction);

    /// <summary>The front rider asks its mount to ram.</summary>
    public static WorldIntent MountRam(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.MountRam, eye, direction);

    /// <summary>A <see cref="NetIntentKind.ScanStart"/> (or, when <paramref name="complete"/>, a
    /// <see cref="NetIntentKind.ScanComplete"/>) on <paramref name="target"/>.</summary>
    public static WorldIntent Scan(Vector3 eye, Vector3 direction, in Magic.Book.ScanTarget target, bool complete) =>
        new(complete ? NetIntentKind.ScanComplete : NetIntentKind.ScanStart, eye, direction, target.X, target.Y, target.Z,
            HasCell: target.Kind == Magic.Book.ScanTargetKind.Block, Slot: (int)target.Kind,
            Recipe: target.Kind is Magic.Book.ScanTargetKind.Moment or Magic.Book.ScanTargetKind.Item ? target.Id : (ushort)0);

    public static WorldIntent ScanCancel(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.ScanCancel, eye, direction);

    public static WorldIntent ChargeStart(Vector3 eye, Vector3 direction, int slot, bool onSelf = false) =>
        new(NetIntentKind.ChargeStart, eye, direction, Slot: slot, Material: onSelf ? (byte)1 : (byte)0);

    public static WorldIntent ChargeRelease(Vector3 eye, Vector3 direction, int slot) =>
        new(NetIntentKind.ChargeRelease, eye, direction, Slot: slot);

    public static WorldIntent CartStrike(Vector3 eye, Vector3 direction, int cartId) =>
        new(NetIntentKind.RailStrike, eye, direction, Slot: cartId);

    public static WorldIntent TrackStrike(Vector3 eye, Vector3 direction, int spanId, float along) =>
        new(NetIntentKind.RailStrike, eye, direction, Slot: spanId, Material: 1, Charge: along);

    public static WorldIntent RailTurn(Vector3 eye, Vector3 direction, int turn) =>
        new(NetIntentKind.RailTurn, eye, direction, Slot: turn);

    public static WorldIntent HookStrike(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.HookStrike, eye, direction);

    public static WorldIntent SceneSkip(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.SceneSkip, eye, direction);

    public static WorldIntent MapTeleport(Vector3 eye, Vector3 direction, int x, int z) =>
        new(NetIntentKind.MapTeleport, eye, direction, x, 0, z, HasCell: true);

    public static WorldIntent RailSteer(Vector3 eye, Vector3 direction, byte input) =>
        new(NetIntentKind.RailSteer, eye, direction, Material: input);

    public static WorldIntent Throw(Vector3 eye, Vector3 direction, float charge01) =>
        new(NetIntentKind.Throw, eye, direction, Charge: charge01);

    public static WorldIntent Shoot(Vector3 eye, Vector3 direction, float charge01, bool offhand) =>
        new(NetIntentKind.Shoot, eye, direction, Charge: charge01, Slot: offhand ? 1 : 0);

    public static WorldIntent FishCast(Vector3 eye, Vector3 direction, float charge01) =>
        new(NetIntentKind.FishCast, eye, direction, Charge: charge01);

    public static WorldIntent FishReel(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.FishReel, eye, direction);

    /// <summary>The bit of <see cref="Slot"/> a <see cref="NetIntentKind.FishInput"/> sets for each held button.</summary>
    public const int FishLeftBit = 1, FishRightBit = 2;

    public static WorldIntent FishInput(Vector3 eye, Vector3 direction, bool left, bool right) =>
        new(NetIntentKind.FishInput, eye, direction, Slot: (left ? FishLeftBit : 0) | (right ? FishRightBit : 0));

    public static WorldIntent FishBait(Vector3 eye, Vector3 direction, ushort baitId) =>
        new(NetIntentKind.FishBait, eye, direction, Recipe: baitId);

    /// <summary><paramref name="charge"/> is the share of a full charge a <see cref="NetAttackKind.SwordHeavy"/> was let
    /// go with; no other attack carries one.</summary>
    public static WorldIntent AttackWith(Vector3 eye, Vector3 direction, NetAttackKind attack, float charge = 0f) =>
        new(NetIntentKind.Attack, eye, direction, Attack: attack, Charge: charge);

    public static WorldIntent Respawn(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.Respawn, eye, direction);

    public static WorldIntent Cast(Vector3 eye, Vector3 direction, int slot, bool onSelf = false) =>
        new(NetIntentKind.Cast, eye, direction, Slot: slot, Material: onSelf ? (byte)1 : (byte)0);

    /// <summary>Whether a <see cref="NetIntentKind.Cast"/> or <see cref="NetIntentKind.ChargeStart"/> is cast on the
    /// caster itself (sneak + right-click; protocol 169).</summary>
    public bool OnSelf => Material != 0;

    public static WorldIntent Reap(Vector3 eye, Vector3 direction, Vector3 cell) =>
        new(NetIntentKind.Reap, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true);

    public static WorldIntent StumpHit(Vector3 eye, Vector3 direction, Vector3 cell) =>
        new(NetIntentKind.StumpHit, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true);

    public static WorldIntent Hammer(Vector3 eye, Vector3 direction, Vector3 cell) =>
        new(NetIntentKind.Hammer, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true);

    public static WorldIntent Waystone(Vector3 eye, Vector3 direction, (int X, int Y, int Z) destination) =>
        new(NetIntentKind.Waystone, eye, direction, destination.X, destination.Y, destination.Z, HasCell: true);

    public static WorldIntent Forge(Vector3 eye, Vector3 direction, Vector3 cell, ushort resultId) =>
        new(NetIntentKind.Forge, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true, Recipe: resultId);

    public static WorldIntent Dodging(Vector3 eye, Vector3 direction, DodgeDirection dodge) =>
        new(NetIntentKind.Dodge, eye, direction, Dodge: dodge);

    public static WorldIntent AirJump(Vector3 eye, Vector3 direction) =>
        new(NetIntentKind.AirJump, eye, direction);

    /// <summary>The bit of a <see cref="NetIntentKind.SideConfig"/> intent's <see cref="Material"/> that switches a pipe
    /// side's connection off.</summary>
    public const byte SideConfigOffBit = 4;

    public static WorldIntent SideConfig(Vector3 eye, Vector3 direction, Vector3 cell, int face,
        Simulation.Logistics.SideRole role, bool connected, int port = Simulation.Logistics.SideRoles.AutoPort) =>
        new(NetIntentKind.SideConfig, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true, Slot: face,
            Material: (byte)((byte)role | (connected ? 0 : SideConfigOffBit)), Recipe: (ushort)(port + 1));

    /// <summary>The station port a <see cref="NetIntentKind.SideConfig"/> intent points the side at (-1 auto).</summary>
    public int SidePort => Recipe - 1;

    /// <summary>The role a <see cref="NetIntentKind.SideConfig"/> intent sets.</summary>
    public Simulation.Logistics.SideRole SideRole => (Simulation.Logistics.SideRole)(Material & 3);

    /// <summary>Whether a <see cref="NetIntentKind.SideConfig"/> intent leaves a pipe's side connected.</summary>
    public bool SideConnected => (Material & SideConfigOffBit) == 0;

    public static WorldIntent PickRecipe(Vector3 eye, Vector3 direction, Vector3 cell, int pick) =>
        new(NetIntentKind.PickRecipe, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true, Slot: pick);

    public static WorldIntent OrbTable(Vector3 eye, Vector3 direction, (int X, int Y, int Z) cell, Interaction.OrbTableMove move) =>
        new(NetIntentKind.OrbTable, eye, direction, cell.X, cell.Y, cell.Z, HasCell: true, Slot: move.Value,
            Recipe: move.Id, Material: (byte)move.Action);

    public static WorldIntent TakeStationTool(Vector3 eye, Vector3 direction, (int X, int Y, int Z) cell, int upgrade) =>
        new(NetIntentKind.TakeStationTool, eye, direction, cell.X, cell.Y, cell.Z, HasCell: true, Slot: upgrade);

    public static WorldIntent WireHang(Vector3 eye, Vector3 direction, (int X, int Y, int Z) start, (int X, int Y, int Z) end,
        ushort itemId) =>
        new(NetIntentKind.WireHang, eye, direction, start.X, start.Y, start.Z, HasCell: true, NormalX: (sbyte)(end.X - start.X),
            NormalY: (sbyte)(end.Y - start.Y), NormalZ: (sbyte)(end.Z - start.Z), Recipe: itemId);

    public static WorldIntent WireCut(Vector3 eye, Vector3 direction, int spanId) =>
        new(NetIntentKind.WireCut, eye, direction, Slot: spanId);

    /// <summary>The move an <see cref="NetIntentKind.OrbTable"/> intent makes.</summary>
    public Interaction.OrbTableMove TableMove => new((Interaction.OrbTableAction)Material, Recipe, Slot);

    public static WorldIntent SelectMetal(Vector3 eye, Vector3 direction, Vector3 cell, byte materialId) =>
        new(NetIntentKind.SelectMetal, eye, direction, (int)cell.X, (int)cell.Y, (int)cell.Z, HasCell: true,
            Material: materialId);
}
