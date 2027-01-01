using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Text;
using VoxelEngine.Networking.ServerSide;

namespace VoxelEngine.Networking;

/// <summary>The message id on the wire (the first byte of every framed payload).</summary>
public enum NetMessage : byte
{
    ClientHello = 1,
    ServerHello = 2,
    KeepAlive = 3,
    /// <summary>Client to server: <c>(string line)</c>, one line the player typed (a <c>/</c> command runs on the server
    /// for that player).</summary>
    ChatSend = 10,
    /// <summary>Server to clients: one chat line, its kind, sender, text and optional link
    /// (<see cref="ChatMessageCodec"/>).</summary>
    ChatMessage = 11,
    /// <summary>Client to server: <c>(Vector3 eye, float yaw, float pitch, byte flags, int
    /// correctionAck)</c>. The flags are a creative/flight request (<see cref="NetPlayerFlags"/>);
    /// the ack is the sequence id of the newest <see cref="PlayerCorrection"/> the client has
    /// applied (0 before any), and the server ignores the position until it acks the newest one.</summary>
    PlayerState = 20,
    PlayerList = 21,
    PlayerJoined = 22,
    PlayerLeft = 23,
    /// <summary>Server to one client: the player's server-owned status,
    /// <c>(byte flags, int health, bool dead, Vector3 knockbackImpulse, float lift, byte air, int mana, int maxMana)</c>
    /// (<see cref="PlayerStatusCodec"/>): the creative and flight modes the server granted, the
    /// health pool, whether the player is dead, a mob hit's shove for the client's own physics
    /// to apply (zero when none), the air in whole steps and the mana pool in whole units. Sent when the status changed and when a mode request was refused.</summary>
    PlayerStatus = 24,
    /// <summary>Server to one client: <c>(int seq, Vector3 eye, float yaw)</c>, an illegal move (or a respawn, or a fight
    /// that gathers its players) put the player at <c>eye</c>, turned to <c>yaw</c> or, when that is NaN, looking as it did.
    /// The client snaps there and acks <c>seq</c> in every following <see cref="PlayerState"/>.</summary>
    PlayerCorrection = 25,
    /// <summary>Retired in protocol 3: a raw client-authored cell write. A server refuses it and
    /// answers with the cell's authoritative state; clients send <see cref="WorldIntent"/>s.</summary>
    BlockEdit = 30,
    /// <summary>Server to one client: the sequence id of the intent it answers, then the
    /// authoritative state of the cells around that intent's target (a batch of
    /// <see cref="NetCellChange"/>).</summary>
    BlockCorrection = 31,
    TimeSync = 40,
    ChunkRequest = 50,
    ChunkData = 51,
    ColumnRequest = 52,
    /// <summary>Server to one client: <c>(int cx, int cz, bytes ColumnTerrain payload)</c>, one
    /// chunk column's heights, water levels and corner climate (<see cref="ChunkNetCodec.EncodeColumn"/>).</summary>
    ColumnTerrain = 53,
    LodRegionRequest = 54,
    /// <summary>Retired single-frame LOD payload; protocol 69 uses the bounded page exchange.</summary>
    LodRegionData = 55,
    BlockChanges = 56,
    LodRegionBegin = 57,
    LodRegionPage = 58,
    LodRegionComplete = 59,
    /// <summary>Server to clients: one relevant LOD key, or level -1 for bounded global fallback.</summary>
    LodRegionInvalidate = 76,
    /// <summary>Client completion, rejection or cancellation of one nonce and region key.</summary>
    LodRegionAck = 69,
    EntityList = 60,
    /// <summary>Server broadcast: the campfire, quern, kiln and cast-mold block entities the clients
    /// draw (<see cref="StationNetCodec"/>).</summary>
    StationState = 61,
    /// <summary>Client to server: <c>(int x, int y, int z)</c>, a request to open the chest at a cell
    /// (<see cref="ChestNetCodec"/>). Answered with a <see cref="ChestContents"/>.</summary>
    ChestOpen = 62,
    /// <summary>Client to server: one <see cref="VoxelEngine.Simulation.Chests.ChestMove"/> against the chest the
    /// player has open. Answered with the chest's contents to everyone who has it open, and the mover's inventory.</summary>
    ChestMove = 63,
    /// <summary>Client to server: the player closed its chest panel.</summary>
    ChestClose = 64,
    /// <summary>Server to one client: the chest the player has open and what it holds, or "closed" when it is
    /// refused, out of reach or gone (<see cref="ChestNetCodec"/>).</summary>
    ChestContents = 65,
    /// <summary>Client to server: <c>(int x, int y, int z, string name)</c>, a request to rename the waystone at a cell
    /// (<see cref="WaystoneNetCodec"/>), accepted only from its first discoverer, the name sanitized. Answered with fresh
    /// <see cref="WaystoneRows"/> either way.</summary>
    WaystoneRename = 66,
    /// <summary>Server to one client: the registry rows of the waystones that player discovered (name, lost flag, whether
    /// it may rename it; <see cref="WaystoneNetCodec"/>). Sent at join and whenever the registry or the player's discovered
    /// list changed.</summary>
    WaystoneRows = 67,
    /// <summary>Server to one client: what the player's activation of a waystone (a replayed <see cref="NetIntentKind.Use"/>)
    /// came to: the cell, its name, whether the player may rename it and whether it was new to the player, so the client
    /// opens the discovery popup or the teleport list (<see cref="WaystoneNetCodec"/>).</summary>
    WaystoneOpened = 68,
    /// <summary>Server to one client: the sequence id of the last intent applied, then that
    /// player's whole inventory.</summary>
    InventoryState = 70,
    /// <summary>Client to server: a sequence id and an <see cref="InventoryIntent"/>.</summary>
    InventoryRequest = 71,
    /// <summary>Client to server: a <see cref="VoxelEngine.Networking.WorldIntent"/> (break, place, use,
    /// throw, attack, cast, hammer, waystone trip) with its sequence id (<see cref="WorldIntentCodec"/>).</summary>
    /// <summary>Server to one client: that player's whole quest progress (<see cref="QuestStateCodec"/>), sent on
    /// join and after every change; the client toasts the quests the snapshot newly completes.</summary>
    QuestState = 75,
    /// <summary>Client request to open a selected held or aimed placed lantern.</summary>
    LanternOpen = 72,
    /// <summary>Server-owned target, fuel and eight-slot storage.</summary>
    LanternContents = 73,
    /// <summary>Client transfer intent against its open lantern.</summary>
    LanternMove = 74,
    WorldIntent = 80,
    /// <summary>Server to one client: the sequence id of an intent and whether it was accepted.
    /// Every intent gets exactly one, in order, after its correction and inventory snapshot.</summary>
    IntentResult = 81,
    /// <summary>Server to one client: the world sounds made near that player since the last pump (a slime's hop, a
    /// mob's hit or death, another player's mining or spell impact), each a group and a position the client plays
    /// positionally (<see cref="SoundEventCodec"/>). Sent only when there is one.</summary>
    SoundEvents = 90,
    /// <summary>Server to one client: what the spells cast near that player showed since the last pump (bolts
    /// launched, beam and chain lines, aura and burst rings, landings), each drawn by the client's own sparks
    /// (<see cref="SpellFxCodec"/>). Sent only when there is one; what the receiving player's own client already
    /// predicted of its own cast is left out.</summary>
    SpellFx = 91,
    /// <summary>Server to every client: a tree it felled (<see cref="TreeFellCodec"/>), which each client runs as a
    /// cosmetic fall of its own; sent after the <see cref="BlockChanges"/> that took its cells.</summary>
    TreeFelled = 92,
    /// <summary>Server to a client: what mined blocks have taken (<see cref="BlockDamageCodec"/>), every damaged one on
    /// join and each change after, which the client draws (a trunk's bite, any other block's cracks) and its own mining
    /// counts on from.</summary>
    BlockDamage = 93,
    /// <summary>Client to server: a group action (<see cref="GroupNetCodec.WriteAction"/>): create, join by invite code
    /// or leave.</summary>
    GroupAction = 94,
    /// <summary>Server to a client: their group (<see cref="GroupNetCodec.WriteState"/>), on join, after each of their
    /// actions and whenever its members or who of them is online changed.</summary>
    GroupState = 95,
    /// <summary>Server to a client: its reel minigame's bar (<see cref="Simulation.Fishing.FishingBarState.WriteNet"/>),
    /// every pump while one is up and once with none when it goes.</summary>
    FishingState = 96,
    /// <summary>Server to one client: the drops collected near that player since the last pump, by anyone, each an
    /// item, its rarity and where it was (<see cref="PickupFxCodec"/>), which the client plays as the pickup's sparkle
    /// and sound. Sent only when there is one.</summary>
    PickupFx = 97,
    /// <summary>Server to one client: <c>(string text)</c>, a line the server shows that player as its toast (a map's
    /// read: <c>MapReadings</c>), the way singleplayer shows its own. One message per toast, oldest first.</summary>
    Toast = 98,
    /// <summary>Server to one client: that player's whole study of the new magic (<see cref="ArcanaStudyCodec"/>: the
    /// things scanned, the aspects learned, the spells discovered and named), on join and after every change, and after
    /// every scan or rename the client asked for, so a refused prediction snaps back.</summary>
    ArcanaStudy = 99,
    /// <summary>Client to server: <c>(string key, string name)</c>, the player's own name for a discovered spell
    /// (<see cref="ArcanaStudyCodec.ReadRename"/>; a blank name clears it). Answered with a fresh <see cref="ArcanaStudy"/>.</summary>
    ArcanaRename = 100,
    /// <summary>Server to one client: <c>(string key)</c>, the spell that player just cast for the first time
    /// (<see cref="Magic.Arcana.CircleKey"/>): its client shows the flourish; the study that holds it follows as
    /// <see cref="ArcanaStudy"/>. Nobody else is told.</summary>
    SpellDiscovered = 101,
    /// <summary>Server to client: the spell bodies in flight near that player (<see cref="SpellBodiesCodec"/>: a
    /// boulder, a bolt), the whole list each time, sent while there are any and once more when the last is gone.</summary>
    SpellBodies = 102,
    /// <summary>Server to one client: no payload. The server refused the grappling hook its last
    /// <see cref="PlayerState"/> reported (no hook worn, a throw inside the cooldown, an anchor out of reach or in no
    /// solid block, <c>GrappleRules.HoldAllowed</c>): the client puts its hook away.</summary>
    GrappleRefused = 103,
    /// <summary>Server to client: track changes (<c>Railway.Net.RailNetCodec</c>): the spans of a column the client
    /// asked for, and every span laid or broken and every switch turned since the last pump.</summary>
    RailTrack = 104,
    /// <summary>Server to client: the carts near the player (<c>Railway.Net.RailNetCodec.WriteCarts</c>), at the entity
    /// pace.</summary>
    RailCarts = 105,
    /// <summary>Server to a client: the blocks on fire (<see cref="BlockFireCodec"/>), every one on join and each
    /// change after (a cell caught, burnt through, was doused or went out), which the client's mirror draws.</summary>
    BlockFire = 106,
    /// <summary>Server to client: electric wires hung and taken down (<c>Electricity.Net.WireNetCodec</c>): those over a
    /// column the client asked for, and every change since the last pump.</summary>
    Wires = 123,
    /// <summary>Server to client: the swarms weapons called that are near that player (<see cref="SwarmsCodec"/>), the whole
    /// list each time: every <see cref="SwarmConfig.NetGapSeconds"/> while there are any, at once when one comes, goes or
    /// changes what it is about, and once more when the last is gone.</summary>
    Swarms = 124,
    /// <summary>Client to server: the player opened a machine's screen (its cell) or closed it.</summary>
    MachineWatch = 125,
    /// <summary>Server to the player with that screen open: what the machine waits for and what the chests against it hold
    /// (<see cref="MachineReportCodec"/>), at once and then whenever it changed.</summary>
    MachineReport = 126,
    /// <summary>Server to one client: the blasts near enough for that player to feel since the last pump
    /// (<see cref="BlastCodec"/>), which its client shows, sounds and shakes to. Sent only when there is one, after the
    /// <see cref="BlockChanges"/> of the holes.</summary>
    Blasts = 127,
    /// <summary>Server to one client: what that player collected or was given since the last pump
    /// (<see cref="PickupNoteCodec"/>), which its HUD shows as the pickup feed's rows, the icons flying to the hotbar and
    /// the first find's toast. Follows the inventory snapshot that holds them.</summary>
    OwnPickups = 107,
    /// <summary>Server to one client: what is written on every sign (<see cref="SignNetCodec"/>), at join and whenever any
    /// of it changed.</summary>
    SignTexts = 108,
    /// <summary>Client to server: a sign's cell, its new lines and their alignment (<see cref="SignNetCodec"/>), taken from
    /// a player within reach of the sign.</summary>
    SignWrite = 109,
    /// <summary>Client to server, no payload: stack what this player holds into the used chests around it
    /// (<see cref="Simulation.Chests.NearbyChests"/>). Answered by the changed inventory and a toast.</summary>
    ChestStackNearby = 110,
    /// <summary>Client to server: the search term of this player's magnifying glass, empty for none
    /// (<see cref="Simulation.Chests.ChestFilter"/>).</summary>
    ChestFilterTerm = 111,
    /// <summary>Server to one client: the cells of the chests around it that hold a match for its term
    /// (<see cref="ChestNetCodec"/>), after a new term and whenever they changed while it holds the glass.</summary>
    ChestFilterMatches = 112,
    /// <summary>Server to one client: no payload. The server refused the open glider its last <see cref="PlayerState"/>
    /// reported (none worn, a climb, a drop it does not allow, <c>GlideClaim</c>): the client folds it.</summary>
    GlideRefused = 113,
    /// <summary>Server to one client: everything that changed about the Lost Gardens' statues (<see cref="StatueNetCodec"/>),
    /// at join and whenever any of it does.</summary>
    GardenStatues = 118,
    /// <summary>Server to one client: what the players did to every Lost Garden puzzle
    /// (<see cref="GardenPuzzleNetCodec"/>), at join and whenever any of it changed.</summary>
    GardenPuzzles = 119,
    /// <summary>Server to the clients near a Lost Garden: something its gates, vines or keys do, to be shown and heard from
    /// its start (<see cref="GardenNetCodec"/>). What it comes to follows with the cells and the station snapshot.</summary>
    GardenShow = 114,
    /// <summary>Server to one client: its player watches these shots from now on, spared from all harm, or is back from them
    /// (<see cref="SceneNetCodec"/>).</summary>
    Scene = 115,
    /// <summary>Client to server: a waypoint to share in the chat (<see cref="WaypointNetCodec"/>). Everyone gets it at the
    /// end of a <see cref="ChatMessage"/>.</summary>
    WaypointShare = 120,
    /// <summary>Server to one client: what the HUD's dungeon strip tells its player about the dungeon they are in, or that
    /// they are in none (<see cref="DungeonReadoutCodec"/>), whenever that changes.</summary>
    DungeonReadout = 121,
    /// <summary>Server to clients: what players' characters look like, by player id (<see cref="PlayerLookCodec"/>). A
    /// joining player gets everyone's and everyone else the new one's, each before the first <see cref="PlayerList"/>
    /// that names them; a look never changes during a session.</summary>
    PlayerLooks = 122,
}

/// <summary>
/// A client's inventory intent the server applies authoritatively to that player's own inventory
/// (see <see cref="InventoryIntent"/> for each one's fields and <see cref="InventoryIntentRules"/>
/// for what the server accepts).
/// </summary>
public enum NetInventoryAction : byte
{
    SelectSlot = 0,
    DropSelected = 1,
    DropAllSelected = 2,
    Equip = 3,
    Craft = 4,
    CreativeGrant = 5,
    CreativeClear = 6,
    PickBlock = 7,
    SelectStaffSlot = 8,
    /// <summary>Unbinds a slot of the held staff.</summary>
    ClearStaffSlot = 10,
    /// <summary>Wears an owned gear instance in an equipment slot: <c>Slot</c> and <c>Id</c> (the instance id).</summary>
    EquipGear = 11,
    /// <summary>Takes off the gear worn in an equipment slot: <c>Slot</c>.</summary>
    UnequipGear = 12,
    /// <summary>Moves a hotbar slot's contents into another: <c>Slot</c> is the source, <c>Id</c> the destination slot.</summary>
    MoveSlot = 13,
    /// <summary>Empties a hotbar slot: <c>Slot</c>. The item stays in its pool.</summary>
    ClearSlot = 14,
    /// <summary>Swaps the selected hotbar slot with the offhand. The offhand is named by slot index
    /// <c>Inventory.OffhandIndex</c> in <c>Equip</c>, <c>MoveSlot</c> and <c>ClearSlot</c>.</summary>
    SwapHands = 15,
    /// <summary>A creative player's quest edit: <c>Recipe</c> is the quest id, <c>Count</c> 1 earns it (and every
    /// quest it depends on), 0 unearns it (and every quest that depends on it).</summary>
    CreativeQuest = 16,
    /// <summary>Binds a spell circle into a slot of the held staff (the circle screen): <c>Slot</c> and <c>Recipe</c>,
    /// the circle's text (<c>SpellCircle.ToText</c>). The server spends the orbs (<c>HeldCircles.TryBind</c>).</summary>
    BindCircle = 18,
    /// <summary>Throws an item of the inventory onto the ground, in hand or not (the Q key over the open panel):
    /// <c>IsTool</c>, <c>Id</c> (an instance id, or a stackable's item id) and <c>Count</c>, 1 for the whole stack.</summary>
    DropItem = 19,
}

/// <summary>
/// Length-prefixed framing over a byte stream: each message is a 4-byte little-endian length
/// followed by that many payload bytes (the first of which is the <see cref="NetMessage"/> id).
/// GL-free and content-free, shared by the client and the server.
/// </summary>
public static class NetFraming
{
    /// <summary>The protocol version both ends must agree on in their hellos. 2: per-player
    /// inventories and the extended <see cref="NetInventoryAction"/> intents. 3: world intents
    /// replace raw block edits, every intent carries a sequence id answered by an
    /// <see cref="NetMessage.IntentResult"/>, corrections and inventory snapshots carry the id they
    /// answer, and station state and player status are broadcast. 4: the server owns each player's
    /// status, so <see cref="NetMessage.PlayerStatus"/> carries the health, the dead flag and a
    /// mob hit's knockback; the server corrects illegal moves with a
    /// <see cref="NetMessage.PlayerCorrection"/> that every following
    /// <see cref="NetMessage.PlayerState"/> acks; and a respawn is a
    /// <see cref="NetIntentKind.Respawn"/> world intent. 5: a column answer is the whole
    /// <see cref="VoxelEngine.Chunks.ColumnTerrain"/> (heights, water levels, corner climate), so a
    /// client derives nothing from worldgen. 6: <see cref="NetMessage.EntityList"/> also carries
    /// primed blocks and falling blocks (<see cref="NetEntityKind.PrimedBlock"/>,
    /// <see cref="NetEntityKind.FallingBlock"/>), which a client draws as display-only mirrors.
    /// 7: each <see cref="NetMessage.PlayerList"/> entry ends with the player's last
    /// <see cref="NetPlayerAction"/> and its counter, and the player flags carry cosmetic movement bits.
    /// 8: reserved (an entity kind since removed). 9: <see cref="NetMessage.PlayerStatus"/> ends with the player's air.
    /// 10: an <see cref="NetIntentKind.Attack"/> intent may carry the sword's swings
    /// (<see cref="NetAttackKind.SwordCut"/>, <see cref="NetAttackKind.SwordBackCut"/>,
    /// <see cref="NetAttackKind.SwordChop"/>) and the player list their <see cref="NetPlayerAction"/>s; an
    /// older peer would refuse the intent as malformed and drop the connection.
    /// 11: <see cref="NetMessage.PlayerStatus"/> ends with the player's mana and its max.
    /// 12: a <see cref="NetIntentKind.Cast"/> world intent (with its slot) and the
    /// <see cref="NetInventoryAction.SelectStaffSlot"/> inventory action; an older peer would refuse
    /// either as malformed.
    /// 13: every <see cref="NetMessage.EntityList"/> entry ends with a status-effect byte mask and
    /// <see cref="NetMessage.PlayerStatus"/> ends with the player's effect mask; an older peer would
    /// misread the frames.
    /// 14: the <c>BindStaffSlot</c> (gone since 285) and
    /// <see cref="NetInventoryAction.ClearStaffSlot"/> inventory actions (the MG-7 spell table); an
    /// older peer would refuse them as malformed.
    /// 15: the <c>InventoryState</c> snapshot carries the player's known spell parts (MG-8), which an
    /// older client would ignore and so bind against nothing. <see cref="NetPlayerAction.Cast"/> (8) was added
    /// later without a bump: the player list's action byte is read unchecked and an older client simply plays
    /// no gesture for an action it does not know.
    /// 16: a crucible carries one entry per metal (the alloy kiln): the <see cref="NetMessage.StationState"/>
    /// kiln entry writes a metal count and each metal's molten and pending ml, and the inventory snapshot's
    /// crucible a <c>Metals</c> list; an older peer would misread the station frames.
    /// 17: <see cref="NetMessage.EntityList"/> also carries the hell mobs (<see cref="NetEntityKind.Hellbrute"/>,
    /// <see cref="NetEntityKind.Cinderwitch"/>); an older client would not draw them.
    /// 18: <see cref="NetMessage.EntityList"/> also carries the sky mobs (<see cref="NetEntityKind.Galeraptor"/>,
    /// <see cref="NetEntityKind.Cloudgolem"/>); a flyer's whole position rides the entry as for every mob, and its
    /// flight follows from its kind; an older client would not draw them. A hell or sky mob's attack count was put
    /// in its entry's ammo field later without a bump: the layout is unchanged, an older client ignores the field
    /// and an older server's 0 simply plays no attack clip.
    /// 19: the <see cref="NetInventoryAction.EquipGear"/> and <see cref="NetInventoryAction.UnequipGear"/> inventory
    /// actions, and the inventory snapshot carries the worn gear (<c>Equipped</c>) and the rolled modifiers of each
    /// gear instance; an older peer would refuse either action as malformed.
    /// 20: the chest messages (<see cref="NetMessage.ChestOpen"/>, <see cref="NetMessage.ChestMove"/>,
    /// <see cref="NetMessage.ChestClose"/>, <see cref="NetMessage.ChestContents"/>); chest contents are per player and never
    /// ride the station broadcast. An older peer would ignore them, so a chest would never open.
    /// 21: each <see cref="NetMessage.PlayerList"/> entry ends with one byte per armor slot, the item id of the visible armor
    /// piece that player wears (0 for none), so others see it on the body; an older peer would misread every entry.
    /// 22: the iron works. <see cref="NetMessage.StationState"/> ends with the bloomeries and the anvils (after the
    /// cast molds), and <see cref="NetIntentKind.Hammer"/> works a bloom on an anvil; an older peer would misread the
    /// station frames and refuse the intent as malformed.
    /// 23: <see cref="NetEntityKind.Sandworm"/> (the boss: a mob entry for its head, its phase in the ammo field) and
    /// <see cref="NetEntityKind.SandwormTarget"/> (the point it is about to surface at); an older client would not
    /// draw it.
    /// 24: waystones. A <see cref="NetIntentKind.Waystone"/> world intent (the destination's cell) asks for a trip from the
    /// waystone the player stands at; the server discovers a waystone on a replayed <see cref="NetIntentKind.Use"/> and
    /// answers with <see cref="NetMessage.WaystoneOpened"/>, keeps each player's <see cref="NetMessage.WaystoneRows"/> (the
    /// registry rows of its discovered waystones) current, and takes a <see cref="NetMessage.WaystoneRename"/> from a
    /// waystone's first discoverer. An older peer would refuse the intent as malformed and never open a waystone.
    /// 25: <see cref="NetEntityKind.Skeleton"/> (the battle tower's skeleton): its tower tier in the item byte, its attack
    /// count (melee even, shot odd) in the ammo field; an older client would not draw it.
    /// 26: the battle tower locks appended at the end of <see cref="NetMessage.StationState"/> (each tower's cell, center,
    /// radius and per floor its band, piles left, skeletons left and door bit); an older peer would misread the station
    /// frames.
    /// 27: each tower's altar state byte (<see cref="Simulation.Tower.TowerAltarState"/>) appended after its floors in
    /// <see cref="NetMessage.StationState"/>; an older peer would misread the station frames. Also
    /// <see cref="NetEntityKind.SkeletonKing"/> (the tower's boss): its attack count in the ammo field (slam, volley, summon
    /// by remainder modulo 3), its fight phase in the item byte; an older client would not draw it.
    /// 28: the eye's cave biome (<see cref="WorldGen.Caves.CaveBiome"/>) appended to <see cref="NetMessage.PlayerStatus"/>;
    /// an older peer would misread the status.
    /// 29: the cave mobs (<see cref="NetEntityKind.Shardling"/>, <see cref="NetEntityKind.Sporeling"/>,
    /// <see cref="NetEntityKind.Magmaborn"/>) in <see cref="NetMessage.EntityList"/>, their depth tier in the item byte and
    /// attack count in the ammo field; an older client would not draw them.
    /// 30: every <see cref="NetMessage.ChatMessage"/> ends with an optional link (<see cref="ChatMessageCodec"/>): its
    /// suggested command, empty for none, then its start and length in the text; the server's <c>/locate</c> answers with
    /// one. An older peer would misread the frame.
    /// 31: a <see cref="NetEntityKind.Skeleton"/>'s item byte packs its role and outfit above its tier
    /// (<see cref="Entities.TowerMobs.Skeleton.PackLook"/>); an older client would read a warrior or an armored skeleton as a
    /// different tier.
    /// 32: the anvil forge. Each anvil in <see cref="NetMessage.StationState"/> ends with its stacked metal's id and count,
    /// and a <see cref="NetIntentKind.Forge"/> world intent (the anvil's cell and the recipe's result id) forges from that
    /// stack; an older peer would misread the station frames and refuse the intent as malformed.
    /// 33: block and item ids are two bytes (<see cref="PacketWriter.WriteId"/>) everywhere an id travels: the chunk
    /// payload (one little-endian ushort per cell), cell changes and corrections, entity item ids, worn armor, inventory
    /// and world intents and the station frames; an older peer would misread every frame carrying an id.
    /// 34: the chunk payload is the palette form (a mode byte, then one id, or a palette of up to 256 ids with one index
    /// byte per cell, or one little-endian ushort per cell past 256 distinct ids), then the state as before; an older peer
    /// would misread every ChunkData frame.
    /// 35: the <see cref="NetMessage.ServerHello"/> ends with the server's name for every block and item, molten
    /// material, status effect and atlas tile id (<see cref="WireIds"/>), and a client translates every id it reads or
    /// sends through them, so a client whose content is numbered differently still agrees with the server; an equip of
    /// a stackable and a chest deposit carry their id at id width. An older peer would misread the hello.
    /// 36: <see cref="NetMessage.EntityList"/> also carries the wild animals (<see cref="NetEntityKind.Deer"/> onward,
    /// one kind per <c>WildlifeKind</c>); their <see cref="NetEntity.Ammo"/> is the count of their action clips like any
    /// realm mob's. An older client would not draw them.
    /// 37: two more wild animals (<see cref="NetEntityKind.Crow"/>, <see cref="NetEntityKind.Dragonfly"/>), and a wild
    /// animal's <see cref="NetEntity.ItemId"/> carries its posture (<c>Animal.Posture</c>); an older client would not
    /// draw the new kinds.
    /// 38: <see cref="NetMessage.StationState"/> ends with the cells of the chests at least one player has open
    /// (<c>ChestLids.WriteNet</c>), so every client swings those lids open and shut; an older peer would misread the
    /// station frames.
    /// 39: the spiders (<see cref="NetEntityKind.Spider"/>, <see cref="NetEntityKind.SpiderBroodmother"/>) in
    /// <see cref="NetMessage.EntityList"/>: cave mobs whose item field also carries the face they cling to above the
    /// tier byte (<c>CrawlerMob.PackStance</c>) and whose yaw is the heading's angle on that face; an older client would
    /// not draw them.
    /// 40: the scorpion (<see cref="NetEntityKind.Scorpion"/>), a crawler on the wire like the spiders; its attack
    /// count names pinch (even) and sting (odd). An older client would not draw it.
    /// 41: the chest moves <see cref="Simulation.Chests.ChestMoveKind.LootAll"/> and
    /// <see cref="Simulation.Chests.ChestMoveKind.QuickStack"/>; an older server would refuse them as malformed.
    /// 42: the hotbar's own drags, the <see cref="NetInventoryAction.MoveSlot"/> and <see cref="NetInventoryAction.ClearSlot"/>
    /// inventory actions; an older server would refuse them as malformed. The earlier lantern branch also published an
    /// incompatible 42 with lantern requests, placed lanterns in StationState, drop instance payloads and held id/light.
    /// 43: the independent historical bridge branch also used this number for a different layout. Upstream
    /// 43: a <see cref="NetEntityKind.Skeleton"/>'s item byte packs only its role and outfit (<see cref="Entities.TowerMobs.Skeleton.PackLook"/>),
    /// since a skeleton no longer has a floor tier; an older client would read a warrior or an armored skeleton as a
    /// different look.
    /// 44: the <see cref="NetMessage.SoundEvents"/> message, the world sounds the server's simulation made near a
    /// player (<see cref="SoundEventCodec"/>); an older client would not know the message and an older server would
    /// leave its clients deaf to every mob. The historical lantern integration also published an incompatible 44,
    /// combining upstream 42's hotbar actions with lantern requests, station/drop instance data and held id/light.
    /// 45: the historical independent bridge integration; not compatible with the lantern layout.
    /// 46: combines the lantern layout (messages 72/73/74) with upstream 43's skeleton role/outfit representation
    /// and upstream 44's world sounds (message 90). All historical layouts are refused by the handshake.
    /// The separate planned bridge integration reserves 47.
    /// 48: a spider's attack count names bite (even) and web shot (odd), and a scorpion's pinch, sting and spit by
    /// its remainder of 3 (the spit replays the sting's clip); an older peer would replay the wrong clip.
    /// 49: <see cref="NetMessage.PlayerStatus"/> ends with whether the player may run operator commands
    /// (<see cref="PlayerStatusData.Operator"/>), for the chat's autocomplete; an older peer would misread the frame.
    /// 50: the station snapshot ends with the logs standing on tree stumps, and <see cref="NetIntentKind.StumpHit"/> is a new
    /// intent; an older peer would misread the frame.
    /// 51: <see cref="NetMessage.QuestState"/> sends each player its quest progress; an older client would drop the
    /// unknown message and never see a quest complete.
    /// 52: the station snapshot ends with the crucibles standing on the ground; an older peer would misread the frame.
    /// 53: the station snapshot ends with the ingot piles; an older peer would misread the frame.
    /// 54: each log standing on a stump carries the axe blows it has taken toward its split; an older peer would misread the frame.
    /// 55: the jungle's animals, <see cref="NetEntityKind.CorpseBloom"/> (its posture byte says whether it is open) and
    /// <see cref="NetEntityKind.Centipede"/>, in <see cref="NetMessage.EntityList"/>; an older client would not draw them.
    /// 56: the inventory snapshot carries the battle towers the player marked with tower maps (<c>TowerMarks</c>); an older
    /// client would never show a mark on its map.
    /// 57: <see cref="NetEntityKind"/> 6 is retired; an older client would still expect that entry kind in
    /// <see cref="NetMessage.EntityList"/>.
    /// 58: the offhand slot: the inventory snapshot carries it, <see cref="NetInventoryAction.SwapHands"/> is new, the
    /// equip, move and clear intents may name it, and each <see cref="NetMessage.PlayerList"/> entry ends with the offhand's
    /// held item and lit flag; an older peer would misread the frame.
    /// 59: each floor of a battle tower in the station snapshot ends with the spots of its bone piles (a count byte, then
    /// three floats each); an older peer would misread the frame.
    /// 60: <see cref="NetInventoryAction.CreativeQuest"/> (a creative player's quest earn or unearn, the quest id then an
    /// earn byte); an older peer would refuse it as malformed.
    /// 61: the iron works rework. A bloomery in <see cref="NetMessage.StationState"/> no longer carries its overheat or
    /// slag, and an anvil is a metal stack with a picked recipe and its hits (metal id and count, picked result id, hits,
    /// cooldown) instead of a bloom piece; <see cref="NetIntentKind.Forge"/> now only picks the recipe the hammer's hits
    /// forge. An older peer would misread the station frames.
    /// 62: a drop entry of <see cref="NetMessage.EntityList"/> carries a stuck throw (a landed javelin): its
    /// <see cref="NetEntity.Ammo"/> is what it is stuck in (<c>DropStick</c>, 0 for a loose drop) and its velocity field
    /// then holds the heading of its tip. An older client would draw it as a loose drop sliding along that heading.
    /// 63: the anvil became the work station (anvils, fleshing beams, leather tables). Each work station entry of
    /// <see cref="NetMessage.StationState"/> also carries the finished result waiting on it for its collect item (id and
    /// count, after the cooldown). An older peer would misread the station frames.
    /// 64: <see cref="NetMessage.StationState"/> ends with the tanning vats (cell, block id, water, bark, hides, progress,
    /// leather) after the work stations. An older peer would misread the station frames.
    /// 65: a <see cref="NetEntityKind.CorpseBloom"/>'s posture byte carries, above its open bit, how much of its poison
    /// cloud is left; an older client would read a shut bloom under a cloud as open and draw no cloud.
    /// 66: the sea's animals, <see cref="NetEntityKind.Cod"/>, <see cref="NetEntityKind.Salmon"/>,
    /// <see cref="NetEntityKind.Tuna"/>, <see cref="NetEntityKind.Shark"/> and <see cref="NetEntityKind.Jellyfish"/>, in
    /// <see cref="NetMessage.EntityList"/> (their posture byte says darting or beached); an older client would not draw them.
    /// 67: a <see cref="NetEntityKind.Centipede"/> crawls over walls and ceilings: its posture byte is the face it
    /// holds (<c>CrawlDrive.SurfaceIndex</c>, 0 = airborne) and its yaw the heading's angle on that face; an older
    /// client would draw it lying on a floor.
    /// 69: complete compact tree instances/material/tint/source masks and bounded multipart LOD
    /// regions with per-client completion credit (it also carries 67's crawler posture). It skips 68 and
    /// rejects it: the separate PR15 68 has a different payload meaning and is not part of this branch.
    /// 70: the <see cref="NetEntityKind.Scorchback"/> in <see cref="NetMessage.EntityList"/>; its posture byte is its
    /// stance (<c>Scorchback.Stance</c>: standing, curled, winding up or launched). An older client would not draw it.
    /// 71: the volcano dungeon's <see cref="NetEntityKind.CinderKnight"/> and <see cref="NetEntityKind.Ashcaller"/> in
    /// <see cref="NetMessage.EntityList"/>, their depth tier in the item byte like the cave mobs'. An older client would
    /// not draw them.
    /// 72: the volcano dungeon's first boss, the Magma Tyrant (kind 74, since retired), in
    /// <see cref="NetMessage.EntityList"/>.
    /// 73: the volcano dungeon's boss is the <see cref="NetEntityKind.MagmaElemental"/> (kind 75; 74 is no longer sent), its
    /// emerges and melts counted with its attacks in the ammo field, so a mirror knows from the count whether it is down.
    /// An older client would not draw it.
    /// 74: every airborne projectile (mobs' missiles, players' throws, shrapnel) is a <see cref="NetEntityKind.Projectile"/>
    /// in <see cref="NetMessage.EntityList"/>, its thrower's id in the ammo field. An older client would not draw them.
    /// 75: the top bit of the posture byte of a wild animal that sleeps (<c>Animal.NetPosture</c>) says it is asleep;
    /// an older client would leave it standing.
    /// 76: a kiln's bake chamber (input, count, timer, waiting result and count) at the end of each kiln record of
    /// <see cref="NetMessage.StationState"/>.
    /// 77: the alloy furnace is a smeltery: each kiln record carries its picked pour metal before the bake chamber, each
    /// cast record whether a faucet pours it, and <see cref="NetIntentKind.SelectMetal"/> picks a smeltery's metal.
    /// 78: each kiln record ends with its carburizer (blooms, coke, finished steel blooms, progress, heat).
    /// 79: the Skeleton King has five attack variants (slam, volley, summon, eruption, rain), so its attack count's
    /// remainder names one of five; an older client would play the wrong clip.
    /// 80: the sandworm's spit phase (<see cref="Entities.Sandworms.SandwormPhase.Spit"/>) in its phase field.
    /// 81: the jungle stalker and the venom spitter (<see cref="NetEntityKind.JungleStalker"/>,
    /// <see cref="NetEntityKind.VenomSpitter"/>) in <see cref="NetMessage.EntityList"/>; an older client would not draw them.
    /// 82: every <see cref="NetMessage.EntityList"/> entry ends with a mob's regional danger byte
    /// (<see cref="Entities.RegionDanger.Pack"/>: tier and elite trait).
    /// 83: the fire salamander and the fire wisp (<see cref="NetEntityKind.FireSalamander"/>,
    /// <see cref="NetEntityKind.FireWisp"/>) in <see cref="NetMessage.EntityList"/>; an older client would not draw them.
    /// 84: the sky jellyfish (<see cref="NetEntityKind.SkyJellyfish"/>) in <see cref="NetMessage.EntityList"/>; an older
    /// client would not draw it, nor stand on it.
    /// 85: the <c>StudyItem</c> inventory action (the old codex, removed in 178), the studied items in the
    /// inventory snapshot, and a staff slot's keys now holding stage separators and reagents; an older server
    /// would refuse the action and an older client could not read such a slot.
    /// 86: the <see cref="NetMessage.SpellFx"/> message, the spell visuals the server's simulation made near a
    /// player; an older client would not know the message and an older server would show other players no spell.
    /// 87: the guard (CB-4): <see cref="NetPlayerFlags.Guarding"/>, which the server now acts on, and the
    /// blocked-blow count at the end of <see cref="NetMessage.PlayerStatus"/>; an older client's status would be short.
    /// 88: the heavy blow (CB-5): <see cref="NetAttackKind.SwordHeavy"/> and
    /// <see cref="NetPlayerAction.SwordHeavy"/>; an older server would refuse the attack.
    /// 89: champions and mob guards (CB-6, CB-7): the danger byte's new layout (tier, trait, champion
    /// flag) and a guard byte ending every <see cref="NetMessage.EntityList"/> entry (<see cref="NetEntity.Guard"/>); an
    /// older peer would misread every entry after the first.
    /// 90: the sandworm's ridge phase (<see cref="Entities.Sandworms.SandwormPhase.Ridge"/>) in its entry's phase field; an
    /// older client would show it as the thump.
    /// 91: the goblin chieftain (<see cref="NetEntityKind.GoblinChieftain"/>) in <see cref="NetMessage.EntityList"/>; an
    /// older client would not draw it.
    /// 92: the dodge: <see cref="NetIntentKind.Dodge"/> and the three dodge <see cref="NetPlayerAction"/>s; an older
    /// server would drop the client for the unknown intent.
    /// 93: the diagonal dodges (<see cref="Player.Dodge.DodgeDirection.BackLeft"/> and <c>BackRight</c> in the dodge
    /// intent, <see cref="NetPlayerAction.DodgeBackLeft"/> and <c>DodgeBackRight</c>); an older server would drop the
    /// client for the unknown direction.
    /// 94: <see cref="NetInventoryAction.CreativeClear"/> starts with an instance flag and may name one tool or gear
    /// instance (the creative panel's instance rows); an older peer would misread the frame.
    /// 95: <see cref="NetMessage.TreeFelled"/>, a felled tree each client runs as a cosmetic fall; an older client would
    /// drop the connection on the unknown message.
    /// 96: <see cref="NetIntentKind.BreakAbort"/> and <see cref="NetMessage.BlockDamage"/>: a break that ends short is
    /// reported, the others' swing stops with it and a natural trunk keeps its chop damage, synced to every client; an
    /// older server would drop the client for the unknown intent.
    /// 97: every <see cref="NetMessage.PlayerList"/> entry ends with a dead flag, which lays the player's body down on
    /// the others' screens until the respawn; an older peer would misread every entry after the first.
    /// 98: <see cref="NetIntentKind.UseCharge"/> and <see cref="NetPlayerAction.UseCharge"/>: a timed use's wind-up shows
    /// on the other clients; an older server would drop the client for the unknown intent.
    /// 99: <see cref="NetMessage.GroupAction"/> and <see cref="NetMessage.GroupState"/>, the player groups; an older peer
    /// would drop the connection on the unknown message.
    /// 100: <see cref="Magic.SpellFxKind.Cast"/>, a remote cast's burst in its element's color with its cast or fizzle
    /// sound; an older client would refuse the frame for the unknown kind.
    /// 101: the Skeleton King's entity item field carries its ward above the phase byte
    /// (<c>SkeletonKing.NetWardBit</c>).
    /// 102: <see cref="NetEntityKind.SandwormSegment"/>, a sandworm's body segments, so every client draws the server's
    /// body.
    /// 103: every <see cref="NetMessage.PlayerList"/> entry ends with the player's status-effect mask, which the others
    /// tint it with and shed the particles of; an older peer would misread every entry after the first.
    /// 104: <see cref="NetIntentKind.HeavyCharge"/> and <see cref="NetPlayerAction.HeavyCharge"/>/<c>HeavyChargeLowered</c>:
    /// a raised heavy blow shows on the other clients; an older server would drop the client for the unknown intent.
    /// 105: a primed block's and a falling block's entity entries carry their velocity, which a client's mirror moves on
    /// along between snapshots.
    /// 106: <see cref="Magic.SpellFxKind.Beam"/> (a channeled beam's laser, its size the element's glow); an older client
    /// would refuse the whole spell effect frame for the unknown kind.
    /// 107: <see cref="NetIntentKind.Shoot"/> and <see cref="NetPlayerAction.BowRelease"/>/<c>BowLowered</c>, the bow's
    /// shot; a bow's draw is sent as <see cref="NetIntentKind.UseCharge"/>; a projectile entry's yaw carries its gravity
    /// share and its health the critical flag (<see cref="NetEntity.NetProjectileCritical"/>).
    /// 108: <see cref="NetMessage.TimeSync"/> carries the weather (cloudiness, precipitation, storm as floats) after the
    /// clock, and <see cref="NetMessage.PlayerStatus"/> ends with the surface biome under the eye; an older peer would
    /// misread both; the critters (<see cref="NetEntityKind.Firefly"/>, <c>Butterfly</c>, <c>Beetle</c>, <c>Frog</c>) in
    /// <see cref="NetMessage.EntityList"/>, which an older client would refuse.
    /// 109: <see cref="NetEntityKind.Spiderling"/>, the spiderlings an egg sac hatches; an older client would drop the
    /// unknown kind and never see them.
    /// 110: the scythe's swing: <see cref="NetAttackKind.ScytheReap"/> and <see cref="NetPlayerAction.ScytheReap"/> (the
    /// sweep that strikes) and <see cref="NetIntentKind.Reap"/> (its harvest, asked for as the sweep lands); an
    /// older server would refuse both.
    /// 111: <see cref="NetEntityKind.Crab"/>, the beach's crab; an older client would drop the unknown kind and never
    /// see it.
    /// 112: the sandworm's tail slam, circle and ring phases (<see cref="Entities.Sandworms.SandwormPhase.TailSlam"/>,
    /// <c>Circle</c>, <c>Ring</c>) in its entry's phase field, with its surfacing point sent through them too (where the tail
    /// comes down, the ring's center); an older client would read them as a thump.
    /// 113: <see cref="NetPlayerAction.MineStart"/> and <c>MineEnd</c> in place of a break's two punches: the watchers swing
    /// the held tool on at its pace (an axe's chop) for the whole break; an older client would show no mining at all.
    /// 114: the power networks' speeds (their key cell and a speed byte) at the end of the station snapshot; an older
    /// client would misread the snapshot.
    /// 115: the machines' and item pipes' side roles on the station snapshot and <see cref="NetIntentKind.SideConfig"/>.
    /// 116: the fluid pipes' side roles on the station snapshot.
    /// 117: what each machine holds and its progress, ahead of the machines' side roles on the station snapshot; an older
    /// client would misread the snapshot.
    /// 118: the air jump intent and player action (the cloud boots' poof the others see and hear).
    /// 119: the moths (<see cref="NetEntityKind.Moth"/>, <c>EmberMoth</c>, <c>FrostMoth</c>, <c>AshMoth</c>); an older
    /// client would drop the unknown kinds and never see them.
    /// 120: the beetle's kin (<see cref="NetEntityKind.Scarab"/>, <c>CinderBeetle</c>, <c>DungBeetle</c>,
    /// <c>Ladybug</c>) and the <c>EmberFly</c>, unknown kinds to an older client.
    /// 121: the shell critters (<see cref="NetEntityKind.Snail"/>, <c>CrystalSnail</c>, <c>HermitCrab</c>,
    /// <c>SkullCrab</c>), their posture byte saying whether one is withdrawn; unknown kinds to an older client.
    /// 122: the skittish critters (<see cref="NetEntityKind.Mouse"/>, <c>Lizard</c>, <c>Grasshopper</c>,
    /// <c>Jerboa</c>) and the <c>DartFrog</c>, unknown kinds to an older client.
    /// 123: the deer's kin (<see cref="NetEntityKind.MountainGoat"/>, <c>SnowHare</c>, <c>Penguin</c>), unknown kinds
    /// to an older client.
    /// 124: the rats (<see cref="NetEntityKind.CaveRat"/>, <c>PlagueRat</c>) and the plague, one more status effect in
    /// the effect masks; an older client would drop the kinds and misread the mask.
    /// 125: the shy birds (<see cref="NetEntityKind.Owl"/>, <c>Seagull</c>, <c>Parrot</c>); an older client would
    /// drop them.
    /// 126: the bats, the hummingbird and the wind seed (<see cref="NetEntityKind.Bat"/>, <c>CaveBat</c>,
    /// <c>Hummingbird</c>, <c>WindSeed</c>); an older client would drop them.
    /// 127: the duck and the water strider (<see cref="NetEntityKind.Duck"/>, <c>WaterStrider</c>); an older client
    /// would drop them.
    /// 128: the earthworm and the tumbleweed (<see cref="NetEntityKind.Earthworm"/>, <c>Tumbleweed</c>); an older
    /// client would drop them.
    /// 129: the squirrel (<see cref="NetEntityKind.Squirrel"/>); an older client would drop it.
    /// 130: each power network's capacity and stall after its speed (<c>PowerManager.WriteNet</c>); an older client would
    /// misread the station snapshot.
    /// 131: each machine's picked recipe on the station snapshot (<c>MachineManager.WriteNet</c>) and the
    /// <see cref="NetIntentKind.PickRecipe"/> intent; an older peer would misread both.
    /// 132: a station port per side after each side role on the station snapshot (<c>SideRoles.WriteNet</c>) and in the
    /// <see cref="NetIntentKind.SideConfig"/> intent; an older peer would misread both.
    /// 133: a drop's merged stack size in its entity entry's <see cref="NetEntity.Health"/>; an older client would draw
    /// and count a stack as one item.
    /// 134: a goblin's dormant bit (<c>Goblin.DormantNetBit</c>) over its torch count in the item field; an older client
    /// would draw a dungeon's sleeper standing.
    /// 135: the inventory snapshot carries the dungeons the player discovered (<c>InventoryData.DungeonMarks</c>); an older
    /// client would never draw them.
    /// 136: a far-LOD region is meshed from real blocks and carries its chunk-volume group table instead of tree
    /// proxies and column chunk ranges (<c>LodNetCodec</c>); the server refuses a region it has not scanned yet and
    /// invalidates a region whenever one of its column records changes.
    /// 137: fishing: the <see cref="NetIntentKind.FishCast"/>, <see cref="NetIntentKind.FishReel"/>,
    /// <see cref="NetIntentKind.FishInput"/> and <see cref="NetIntentKind.FishBait"/> intents, the
    /// <see cref="NetEntityKind.Lure"/> entity, the <see cref="NetMessage.FishingState"/> bar and the held rod's bait at
    /// the end of each <see cref="NetMessage.PlayerList"/> entry; an older peer would misread all of them.
    /// 138: hold-to-pour: the <see cref="NetIntentKind.UseRelease"/> intent, and each <see cref="NetMessage.PlayerList"/>
    /// entry ends with the held crucible's molten metal and fill and the mold cell the player is pouring into; an
    /// older peer would misread both.
    /// 139: <see cref="NetMessage.TimeSync"/> ends with the mist weather (a float, <c>WeatherState.Mist</c>) after the
    /// storm; an older peer would misread it.
    /// 140: a <see cref="NetEntityKind.Galeraptor"/> entry's item field is the id of the player it carries (0: none),
    /// which a client pins the bird's mirror over; an older peer would draw the bird below its load.
    /// 141: each sound of a <see cref="NetMessage.SoundEvents"/> message ends with its volume byte
    /// (<c>SoundEventCodec</c>: a landing is as loud as its fall); an older peer would misread the batch.
    /// 142: the animals' entry kinds move to 128 and up, clear of the crawlers, the volcano mobs and the projectile
    /// they had grown into, and the camel (<see cref="NetEntityKind.Camel"/>) joins them; an older peer would build
    /// the wrong entity from every animal.
    /// 143: the <see cref="NetMessage.PickupFx"/> message, every drop collected near a player (its sparkle and sound);
    /// an older client would not know the message.
    /// 144: a far-LOD region travels without its indices and may hold more than 65,536 vertices (<see cref="LodNetCodec"/>);
    /// an older peer would refuse it.
    /// 145: the ledge hold (<c>Player.Ledge.LedgeClimb.ToWire</c>: the held wall's axis and the climb's progress): a byte at
    /// the end of <see cref="NetMessage.PlayerState"/>
    /// and of each <see cref="NetMessage.PlayerList"/> entry; an older peer would misread both.
    /// 146: the trout, the catfish and the King Crab (<see cref="NetEntityKind.Trout"/>, <see cref="NetEntityKind.Catfish"/>,
    /// <see cref="NetEntityKind.KingCrab"/>) join the animals; an older peer would not know their kinds.
    /// 147: tamed animals and mounts: every wild animal entry ends with its tame bond (<see cref="NetBond"/>: its flags,
    /// then its owner's and rider's player ids when tamed); an older peer would misread the entries.
    /// 148: the machines' stroke clocks (<c>MachineManager.WriteNet</c>: a count, then a cell and a float each) follow the
    /// picked recipes in the station snapshot, so a client's trip hammer comes down with the real hit; an older peer would
    /// misread the side roles after them.
    /// 149: volcano maps. The inventory snapshot carries the volcanoes the player marked (<c>InventoryData.VolcanoMarks</c>),
    /// a map's read is searched on the server and spent there only once it found a place (a client no longer predicts the
    /// spend), and <see cref="NetMessage.Toast"/> brings the read's toasts; an older client would never show a volcano mark
    /// nor hear how a read went.
    /// 150: the Magma Elemental's reworked fight: its item field is its fight state (<c>MagmaElemental.PackNet</c>: phase,
    /// spent, shielded, dormant), its attack count names seventeen clips, and each of its live ground marks follows it as a
    /// <see cref="NetEntityKind.MagmaMark"/> entry (<see cref="NetMagmaMark"/>); an older peer would misplay its clips
    /// and show no telegraphs.
    /// 151: staffs. Every player-list entry ends with what the player's staff shows (<c>StaffLookCodec</c>: the color of
    /// the spell it has ready and the channel it holds), which the others draw a held beam from every frame instead of
    /// receiving a beam effect per tick; a <see cref="NetMessage.SpellFx"/> effect ends with its caster's player id, so a
    /// bolt and a cast burst leave that player's drawn staff; and a <see cref="NetIntentKind.UseRelease"/> also follows a
    /// held channel's let-go. An older peer would misread both frames.
    /// 152: the arcana works. <see cref="NetMessage.StationState"/> ends with the alembics (input, progress, steam and
    /// full flags, stir count, gas layers), the orb tables (aspect, empty orbs, the orb being filled, the filled tray) and
    /// the gas pipes' side roles (<c>ArcanaWorks.WriteNet</c>); an older peer would misread the frame's end.
    /// 153: the climate. <see cref="NetMessage.PlayerStatus"/> ends with the heat and cold gauges and the count of the
    /// cold's hits (<c>PlayerStatusCodec</c>), which a client mirrors for its HUD gauge, heat haze, frost crystals, their
    /// hit flash, the cold's slowdown and the warning line; an older peer would misread the frame.
    /// 154: chain armor and furnace parts. Every work station record ends with its second input (id and count) and the
    /// result it last finished (which a trip hammer repeats), every kiln record with whether its retort is fitted, and
    /// every tanning vat record carries the hide its batch holds (a vat tans one bath kind at a time). An older peer
    /// would misread the station snapshot.
    /// 155: the Codex Arcana. The scan intents (<see cref="NetIntentKind.ScanStart"/>, <see cref="NetIntentKind.ScanComplete"/>,
    /// <see cref="NetIntentKind.ScanCancel"/>), a player's study as <see cref="NetMessage.ArcanaStudy"/>, a spell's name
    /// as <see cref="NetMessage.ArcanaRename"/>, and the book's gestures among the player actions
    /// (<see cref="NetPlayerAction.BookScan"/> and on); an older server would drop a client that scans.
    /// 156: the frost lands' mobs: the yeti (<see cref="NetEntityKind.Yeti"/>), the frost stalker
    /// (<see cref="NetEntityKind.FrostStalker"/>) and the frost wisp (<see cref="NetEntityKind.FrostWisp"/>) join the
    /// animals; an older peer would not know their kinds.
    /// 157: desert pyramids. Status-effect masks are two bytes (sixteen effects; the pharaoh's curse is the ninth), the
    /// station snapshot carries each pyramid's record (conquered, woken sarcophagi, trap states) and the mummy and the
    /// pharaoh are entity kinds; an older peer would misread every effect mask and the station snapshot.
    /// 158: the vulture and the giant scarab (<see cref="NetEntityKind.Vulture"/>, <see cref="NetEntityKind.GiantScarab"/>)
    /// join the animals; an older peer would not know their kinds.
    /// 159: the galeraptor's duel. A <see cref="NetEntityKind.Galeraptor"/> entry's item field is its phase
    /// (<c>RaptorPhase</c>) instead of the id of a carried player (it carries nobody now), and its live ground mark
    /// follows it as an entry of its own (kind 83, gone since 201); an older peer would
    /// misplay its clips and take the mark for an unknown entity.
    /// 160: casting spell circles. The <see cref="NetInventoryAction.BindCircle"/> inventory action, the
    /// <see cref="NetMessage.SpellDiscovered"/> and <see cref="NetMessage.SpellBodies"/> messages, a spell effect's
    /// sprite byte (<c>SpellFxCodec</c>) and a held channel's spread and sprite in the player list
    /// (<c>StaffLookCodec</c>, with the <c>Stream</c> channel form); an older peer would misread all three frames.
    /// 161: mounts with seats and stamina. A tamed animal's bond (<see cref="NetBond"/>) carries its saddle count, a rider
    /// per seat and its stamina (with <c>TameBond.ExhaustedBit</c> in its flags) in place of the one rider, and
    /// <see cref="NetMessage.PlayerState"/> ends with the stamina of the mount the player steers (a float, NaN for none,
    /// and an exhausted byte); an older peer would misread both.
    /// 162: the grappling hook. <see cref="NetMessage.PlayerState"/> and each <see cref="NetMessage.PlayerList"/> entry end
    /// with the hook's look (<see cref="GrappleNetCodec"/>: its state, then its point and rope length while it is out), and
    /// <see cref="NetMessage.GrappleRefused"/> puts a refused hook away; an older peer would misread both frames.
    /// 163: the station snapshot ends with the lit charcoal piles (<c>CharcoalPileManager.WriteNet</c>), and a machine
    /// entry carries a stack count and one id and count a stack (a stamp mill's mix); an older peer would misread both.
    /// 164: spell shapes and charging. Each body of <see cref="NetMessage.SpellBodies"/> ends with its shape byte
    /// (<c>SpellBodyShape</c>), each player-list entry's staff look ends with the charge it holds (<c>StaffLookCodec</c>:
    /// an orb count, then two colors and the level while one is held) and knows the <c>Jet</c> channel form, and the
    /// <see cref="NetIntentKind.ChargeStart"/> and <see cref="NetIntentKind.ChargeRelease"/> intents time a charge on
    /// the server; an older peer would misread both frames and refuse the intents.
    /// 165: the railway. The <see cref="NetMessage.RailTrack"/> and <see cref="NetMessage.RailCarts"/> messages and the
    /// <see cref="NetIntentKind.RailStrike"/> and <see cref="NetIntentKind.RailSteer"/> intents; an older peer would drop
    /// the connection on either message or intent.
    /// 166: a chest message names a <see cref="Simulation.Chests.ChestTarget"/> (a cart id, 0 for a chest block, then the
    /// cell): <see cref="NetMessage.ChestOpen"/> and an open <see cref="NetMessage.ChestContents"/> answer carry it, so a
    /// chest cart opens in the chest screen; an older peer would misread both.
    /// 167: the field forms' body shapes (<c>SpellBodyShape</c> 20 to 27) and the <c>time_slowed</c> effect in the
    /// effect mask; an older peer would draw nothing for the first and does not know the second.
    /// 168: <see cref="NetMessage.BlockFire"/>, the blocks on fire; an older client would not know the message.
    /// 169: self casts. The effect mask is 32 bits wide and the cast and charge-start intents carry a self flag; an
    /// older peer would misread both.
    /// 170: tapping rubber trees. The station snapshot ends with the drained tap holes (<c>TapManager.WriteNet</c>: a
    /// count, then each hole's cell and the latex it has left), and each <see cref="NetMessage.PlayerList"/> entry ends
    /// with the tap hole its sap extractor drains (a bool, then the cell and the side byte); an older peer would misread
    /// both frames.
    /// 171: a column's terrain carries its corner sky frost weight after the climate (<see cref="Chunks.ColumnTerrain.SkyFrost"/>,
    /// the sky grass's tint); an older peer would misread the column payload.
    /// 172: a sky mob's entry carries its zone tier in the danger byte's tier bits (<see cref="Entities.Mob.CarriedTier"/>),
    /// since the sky's storeys make the tier depend on the height it spawned at; an older peer would read it as a
    /// regional danger tier.
    /// 173: track is mined blow by blow. A <see cref="NetIntentKind.RailStrike"/> on a span carries the distance along it,
    /// and <see cref="NetIntentKind.RailTurn"/> turns the end of track being placed; an older peer would misread the first
    /// and refuse the second.
    /// 174: every mined block keeps its damage a while and the players' hits on it add up, so
    /// <see cref="NetMessage.BlockDamage"/> covers any block, comes with every hit and carries what the hit dealt and
    /// whether the cell is natural wood; an older peer would misread it.
    /// 175: the <see cref="NetMessage.OwnPickups"/> message, which tells a player what they themselves picked up; an older
    /// client would refuse it.
    /// 176: the chest move <see cref="Simulation.Chests.ChestMoveKind.WithdrawToHotbar"/>; an older server would refuse it
    /// as malformed.
    /// 177: the inventory intent <see cref="NetInventoryAction.DropItem"/>, and gear on the hotbar
    /// (<see cref="NetInventoryAction.Equip"/> of a gear instance); an older server would refuse both.
    /// 178: the old codex is gone: no <c>StudyItem</c> action and no studied items in the inventory snapshot.
    /// 179: a waystone scroll's waystone in the inventory snapshot (<c>ToolData.Scroll</c>); an older client would show
    /// the scroll empty and predict its use wrong.
    /// 180: the signs' <see cref="NetMessage.SignTexts"/> and <see cref="NetMessage.SignWrite"/>; an older peer would
    /// ignore both.
    /// 181: a sign's alignment byte in both; an older peer would misread them.
    /// 182: <see cref="NetMessage.ChestStackNearby"/>; an older server would ignore it.
    /// 183: the magnifying glass's <see cref="NetMessage.ChestFilterTerm"/> and
    /// <see cref="NetMessage.ChestFilterMatches"/>; an older peer would ignore both.
    /// 184: a tamed animal's <see cref="NetBond"/> ends with its owner's name; an older peer would misread the
    /// entity list.
    /// 185: a chop on a wide trunk is shared out over its row (<see cref="Interaction.ChopRow"/>); no frame changed, but an
    /// older client would count its blocks down faster than the server lets them break.
    /// 186: <see cref="NetInventoryAction.DropItem"/> carries how many units to throw (an int, not a whole-stack bool), and
    /// a chest move's count is no longer cut to one chest stack (the "how many?" popup); an older peer would misread the
    /// throw.
    /// 187: the training dummy, <see cref="NetEntityKind.TrainingDummy"/>, in the entity list; an older client would
    /// ignore it.
    /// 188: pyramid maps. The inventory snapshot carries the pyramids the player marked (<c>InventoryData.PyramidMarks</c>);
    /// an older client would never show a pyramid mark.
    /// 189: the Lost Gardens. The station snapshot carries the gardens players came near
    /// (<c>GardenManager.WriteNet</c>, between the pyramids and the charcoal piles) and the inventory snapshot the gardens
    /// the player marked (<c>InventoryData.GardenMarks</c>); an older peer would misread the station snapshot.
    /// 190: the Lost Garden's room mobs, <see cref="NetEntityKind.WokenStatue"/> to <see cref="NetEntityKind.DriftSpore"/>,
    /// in the entity list; an older client would ignore them.
    /// 191: the Lost Garden's bosses, <see cref="NetEntityKind.OldBloom"/> and <see cref="NetEntityKind.AntleredOne"/>, and
    /// their ground marks (<see cref="NetGardenMark"/>) in the entity list; an older client would ignore them.
    /// 192: the Lost Garden's rewards. The intent <see cref="NetIntentKind.HookStrike"/>;
    /// <see cref="NetMessage.PlayerState"/> ends with whether the player's glider is open (a byte), refused by
    /// <see cref="NetMessage.GlideRefused"/>; and each <see cref="NetMessage.PlayerList"/> entry carries, after the hook's
    /// look, which hook the player threw and which glider it holds open (two item ids, 0 for none). An older peer would
    /// misread both frames.
    /// 193: the Lost Garden's gates. Each garden of the station snapshot carries its progress after its conquered flag (its
    /// finished rooms, taken keys and open gates, <c>GardenProgress.WriteNet</c>), <see cref="NetMessage.GardenShow"/> and
    /// <see cref="NetMessage.Scene"/>, and the intent <see cref="NetIntentKind.SceneSkip"/>. An older peer would
    /// misread the station snapshot.
    /// 194: <see cref="NetMessage.GardenStatues"/>, what the Lost Gardens' statues hold and where they look; an older client
    /// would not know the message.
    /// 195: the Lost Garden's puzzles, <see cref="NetMessage.GardenPuzzles"/>. A client lays the puzzles out itself, so one
    /// that lays them out otherwise would show another answer.
    /// 196: the Lost Garden's waterfall rooms. No frame changed, but the puzzle rooms are dealt from one kind more
    /// (<c>GardenPuzzleKinds</c>), so an older client would lay other puzzles out than its server.
    /// 197: five more kinds of those puzzles (holding, watching, channels, path, climb) and another deal of the kinds, so an
    /// older peer would lay out other rooms, pits and statues.
    /// 198: <see cref="NetMessage.Scene"/> carries its camera shots instead of a garden's floor, so any part of the game can
    /// play one; an older peer would misread it.
    /// 199: a <see cref="NetMessage.PlayerCorrection"/> may turn the player too, and a pharaoh's item field says whether its
    /// eyes are lit; an older peer would misread both.
    /// 200: each battle tower of the station snapshot ends with the clock of its end, the forcefield's and the trembling's (a float,
    /// negative before it begins); an older peer would misread the snapshot.
    /// 201: the intent <see cref="NetIntentKind.MapTeleport"/>, a creative player's right-click on its map. An older server
    /// would refuse it as an unknown intent.
    /// 202: the site-locked blocks players placed, which their site's lock does not hold: each <see cref="NetCellChange"/> ends
    /// with whether it is one (a bool) and a chunk's payload with the cells that are (<see cref="ChunkNetCodec"/>). An older
    /// peer would misread both.
    /// 203: an Old Bloom's item field also says whether it is getting over a dead heart, and its sweep comes as one mark an
    /// arm; an older peer would show it idle and lay one vine only.
    /// 204: the station snapshot no longer lists the placed lanterns (a burning one is a block of its own), so an older peer
    /// would misread it; and a <see cref="NetEntityKind.Galeraptor"/> entry is no longer followed by its ground mark (kind
    /// 83), since only a boss's attacks are marked on the ground.
    /// 205: the root of the Lost Garden's channels stands in a planter over a basin and the spring has one outlet. No frame
    /// changed, but a client lays the rooms out itself, so an older one would aim at another piece than its server.
    /// 206: the tools tab holds 32, stackable tools take its room and lanterns the blocks'. No frame changed, but an older
    /// client would cut the server's inventory snapshot to its own eight tools and judge every pickup and craft by them.
    /// 207: the orb table's screen: the intent <see cref="NetIntentKind.OrbTable"/>, and on the station snapshot whether each
    /// table is infusing (a bool before its filled orbs) and how near steam each alembic is
    /// (<see cref="Simulation.Power.SteamReach"/>, two bits of its flags byte, its full flag now the third). An older peer would
    /// misread the snapshot.
    /// 208: an Old Bloom's item field holds a bit for each leaf of its cover, flipped by every blow the leaf shrugs off, and
    /// its barrage's roots are ground marks of a new kind. The Antlered One has a tenth move, its leap, so its attack count
    /// names other clips, and a ground mark that carries it through the air. An older peer would play the wrong clips and
    /// leave it on the floor.
    /// 209: the forest ent, <see cref="NetEntityKind.ForestEnt"/>, in the entity list, its ground marks as
    /// <see cref="NetGardenMark"/> entries; an older client would not know the kind and show nothing where one
    /// stands.
    /// 210: a Lost Garden's floor has as many keys as key gates, its waterfall hides a key instead of opening a gate, and
    /// any of its hidden walls solves the puzzle that asks for one. No frame changed, but a client lays the rooms, keys, gates
    /// and nooks out itself, so an older one would show others than its server's.
    /// 211: a dead player's status ends with its death line, which its death screen shows.
    /// 212: waypoints shared in the chat, <see cref="NetMessage.WaypointShare"/>, and each
    /// <see cref="NetMessage.ChatMessage"/> ends with whether it carries one and the waypoint
    /// (<see cref="WaypointNetCodec"/>); an older peer would misread every chat line.
    /// 213: the dungeon a player is in, <see cref="NetMessage.DungeonReadout"/>, for the strip on their HUD.
    /// 214: the Field Guide. The inventory snapshot carries the creature kinds the player has hit
    /// (<c>InventoryData.Creatures</c>), which the server judges; an older client would never list one.
    /// 215: a <see cref="NetEntityKind.SandwormTarget"/> entry carries the yaw its worm's set piece is laid out by (a ridge's
    /// line, a ring's gap) and comes with a ridge too, and the worm's item field the segment its last blow
    /// struck; an older client would lay the pieces out by the head's own heading. The worm's call, leap, quicksand and coil phases, and
    /// <see cref="NetEntityKind.Quicksand"/>, a pool one of its globs left; an older client would show a worm at rest and
    /// be slowed by nothing it sees.
    /// 216: a projectile entry's health field carries, above its critical flag, how far the bow that shot it was drawn
    /// (<see cref="NetEntity.PackShot"/>), which its trail grows with; an older client would trail no shot but a full
    /// draw's.
    /// 217: character looks. The <see cref="NetMessage.ClientHello"/> ends with the player's look and
    /// <see cref="NetMessage.PlayerLooks"/> tells the others (<see cref="PlayerLookCodec"/>); an older client's hello has
    /// none.
    /// 219: a look has a color for the left eye and an eye that is closed for good; an older client would misread every
    /// look.
    /// 220: a look has scars; an older client would misread every look.
    /// 221: a quern in the station snapshot carries whether a hand turns it and its speed; an older client would misread
    /// every station after it.
    /// 222: a <see cref="NetAttackKind.SwordHeavy"/> attack carries the share of a full charge it was let go with, and the
    /// server times that charge from the <see cref="NetIntentKind.HeavyCharge"/> before it; an older server would misread
    /// the attack.
    /// 223: a garden boss's shockwave mark may cover a sector and start away from its middle (the Antlered One's kick); an
    /// older client would show it running out to every side.
    /// 226: hot metal. Every metal piece has a hot form among the content ids and a bloomery's snapshot carries the metal
    /// heating in its fire; a player entry also carries what the vessel in the offhand holds.
    /// 227: the sky manta, the cloud sheep and the shrine fox (<see cref="NetEntityKind.SkyManta"/>,
    /// <see cref="NetEntityKind.CloudSheep"/>, <see cref="NetEntityKind.ShrineFox"/>) join the animals; an older peer would
    /// not know their kinds.
    /// 228: the buffalo and the cow (<see cref="NetEntityKind.Buffalo"/>, <see cref="NetEntityKind.Cow"/>) join the
    /// animals, a tamed animal's bond carries how full its store of milk is, and the player list the animal somebody is
    /// milking; an older peer would misread both.
    /// 229: the sky's harvest and the drying rack: its row in the stations a peer is sent; an older peer would misread it.
    /// 230: the far LOD's outermost ring (<see cref="LodRegion.DistantLevel"/>), whose groups are four chunks wide, and
    /// region groups that hold one direction each; an older peer would refuse or misread the regions.
    /// 231: a tamed animal's bond says whether it has settled where it stays
    /// (<see cref="Entities.Taming.TameBond.SettledBit"/>); an older client would show it standing.
    /// 232: a cell change's placed mark is a byte of marks, with one for a block that was broken
    /// (<see cref="NetCellChange.Broken"/>); an older peer would read a broken cell as a placed one.
    /// 233: the stations a peer is sent end their works with the timers of the cheeses aging in the world (gone since 253);
    /// an older peer would misread what follows.
    /// 234: a pharaoh's fight: its marks (<see cref="NetPharaohMark"/>) follow it in the entity list and its item field says
    /// whether its ward is up; an older client would misname its moves and see none of them coming.
    /// 235: the spring coiler and the cutter (<see cref="Content.Stations.MachineKind.Coil"/>,
    /// <see cref="Content.Stations.MachineKind.Cut"/>) hold a stack and a picked recipe among the machines, and an
    /// assembler's picks count the wire recipes; an older peer would pick another recipe or drop the machine.
    /// 237: the works end with the coke ovens (<see cref="Simulation.Smithing.CokeOvenManager"/>) and a kiln carries the
    /// liquid fuel in its tank; an older peer would misread both.
    /// 238: the works end with the tools on the crafting stations
    /// (<see cref="Simulation.WorkStations.StationToolManager"/>), and a click in a station's window takes one off
    /// (<see cref="NetIntentKind.TakeStationTool"/>); an older peer would misread the first and refuse the second.
    /// 239: a bit of the posture byte of a wild animal that can be tamed says it pleads for the food it is shown
    /// (<c>Animal.PleadingBit</c>); an older client would show it just standing.
    /// 244: a quern in the station snapshot carries its kind (a spinning wheel and a loom are kept with them), how many of
    /// its input it holds and the turns done on them; an older peer would misread everything after the first.
    /// 245: the sandworm's stand. Its phases follow the coil's, its <see cref="NetEntityKind.SandwormTarget"/> entry carries
    /// the spot it lobs its venom at and comes with a dive too, and a <see cref="NetEntityKind.Quicksand"/> entry says
    /// whether it is a pool of venom; an older client would show a worm at rest.
    /// 246: electricity. The <see cref="NetMessage.Wires"/> message, the <see cref="NetIntentKind.WireHang"/> and
    /// <see cref="NetIntentKind.WireCut"/> intents, the networks' readings and the batteries' charges at the end of the
    /// works (<see cref="Electricity.ElectricManager"/>), a battery item's charge and the dynamo among the machines; an
    /// older peer would misread the works and draw no wires.
    /// 251: the swarms weapons call. The <see cref="NetMessage.Swarms"/> message (<see cref="SwarmsCodec"/>), and a
    /// <see cref="NetIntentKind.Throw"/> of a bolt item (<see cref="Items.ThrowBolt"/>) that comes with no wind-up; an older
    /// peer would show no swarm.
    /// 252: a player entry carries the accessory worn on the eyes after the armor, which the others draw in place of the
    /// character's own eyewear (<see cref="VoxelEngine.Player.ArmorLook"/>); an older peer would misread every entry.
    /// 253: whips. A <see cref="NetIntentKind.HeavyCharge"/> carries a byte, whose 2 lets a whip's lash go, and the
    /// <see cref="NetAttackKind.WhipLash"/> attack its charge; <see cref="NetPlayerAction.WhipRaise"/> and
    /// <see cref="NetPlayerAction.WhipLash"/> show them to the others. An older server would misread the first and refuse the
    /// second.
    /// 254: den maps. The inventory snapshot carries the spider dens the player marked (<c>InventoryData.DenMarks</c>); an
    /// older client would never show a den's mark.
    /// 255: each piece on a drying rack carries the salt rubbed into it (<see cref="Simulation.Drying.RackPeg.Catalyst"/>), and
    /// the works no longer hold the timers of aging cheeses; an older peer would misread the works.
    /// 260: how strongly the underground jungle's haze glows at the eye (<c>UnderJungleLand.EyeGlow</c>) after the cold hits
    /// in <see cref="NetMessage.PlayerStatus"/>; an older peer would misread the status.
    /// 261: the giant wasp (<see cref="NetEntityKind.GiantWasp"/>) joins the wildlife kinds; an older client would drop
    /// it.
    /// 266: both of the two above.
    /// 262: the dinosaurs (<see cref="NetEntityKind.Raptor"/>, <see cref="NetEntityKind.Pterodactyl"/>,
    /// <see cref="NetEntityKind.Triceratops"/>). A tamed animal's <see cref="NetBond"/> ends with what the chests it carries are
    /// called, a chest message names a cart, a mount or a cell (<see cref="ChestNetCodec"/>), and a rider's
    /// <see cref="NetIntentKind.MountRam"/> asks the mount to ram; an older peer would misread every tamed animal.
    /// 267: all of the above.
    /// 268: the jungle shrines somebody opened (<see cref="Simulation.Shrines.JungleShrineManager"/>) in the station snapshot,
    /// after the Lost Gardens; an older peer would misread the stations behind them.
    /// 269: the T-rex (<see cref="NetEntityKind.TRex"/>) joins the wildlife kinds; an older client would drop it.
    /// 270: the chest move <see cref="Simulation.Chests.ChestMoveKind.CreativeDeposit"/>; an older server would refuse it as
    /// malformed.
    /// 271: the forest ent has three more moves (<see cref="Entities.Ents.EntMove"/>), so its attack count goes round a longer
    /// list of clips, and a mark kind of its own (<see cref="Entities.GardenMobs.GardenMarkKind.Topple"/>); an older client would
    /// play the wrong ones.
    /// 272: the bears (<see cref="NetEntityKind.BrownBear"/>, <see cref="NetEntityKind.PolarBear"/>) join the wildlife kinds;
    /// an older client would drop them.
    /// 273: the moose (<see cref="NetEntityKind.Moose"/>) joins the wildlife kinds; an older client would drop it.
    /// 274: the panda (<see cref="NetEntityKind.Panda"/>) joins the wildlife kinds, and a <see cref="NetMessage.PlayerStatus"/>
    /// says whether the eye is over a bamboo forest; an older client would misread every status.
    /// 275: the ostrich (<see cref="NetEntityKind.Ostrich"/>) joins the wildlife kinds; an older client would drop it.
    /// 276: a campfire in the station snapshot lists the burn time of each stick that has burned, and the crumbling sticks
    /// follow the lit piles (<see cref="Simulation.CampfireManager"/>); an older peer would misread every station.
    /// 277: a work station in the station snapshot has no finished result waiting on it any more; an older peer would misread
    /// every station after it.
    /// 278: big machines are built in the world. <see cref="NetIntentKind.PlaceSite"/> begins a building site and the station
    /// snapshot ends with every site and what is in it (<see cref="Simulation.Building.BuildingSiteManager"/>); an older peer
    /// would misread every station.
    /// 279: the inventory snapshot carries the ways the player picked to make things (<c>InventoryData.CraftChoices</c>), and a
    /// craft intent's batch may be as large as a tab's room (<see cref="UI.Crafting.CraftOptions.MaxBatch"/>); an older peer
    /// would forget the ways and refuse the batch.
    /// 280: the machine screen, <see cref="NetMessage.MachineWatch"/> and <see cref="NetMessage.MachineReport"/>.
    /// 281: the inventory snapshot carries the age the player has reached (<c>InventoryData.Age</c>); an older server would
    /// never raise it.
    /// 282: the station snapshot carries barrels where the tanning vats were (their liquids by the ml, their items and the
    /// running recipe, <see cref="Simulation.Barrels.BarrelManager"/>), and a carried barrel's contents ride in the inventory
    /// snapshot; an older peer would misread every station after them.
    /// 283: TNT is gone and explosives are thrown: <see cref="NetEntityKind.LitStick"/> entries for the sticks burning, and
    /// <see cref="NetMessage.Blasts"/>, from which a client shows a blast; an older one would read a stick as a mob.
    /// 284: a <see cref="NetEntityKind.PrimedBlock"/> entry carries the reach of its blast in its yaw field, by which a client
    /// draws a lit barrel as full as it is; an older server would have every one drawn empty.
    /// 285: the rune spells are gone: the <c>BindStaffSlot</c> inventory action, the known spell parts and a staff's bound
    /// parts in the inventory snapshot, and the bolt kind (which moves every later <see cref="Magic.SpellFxKind"/> down by
    /// one) and the speed field of a <see cref="NetMessage.SpellFx"/> effect; an older peer would misread every effect.</summary>
    public const int ProtocolVersion = 285;

    /// <summary>Largest accepted payload, so a bad length can never allocate unbounded memory.</summary>
    public const int MaxPayload = 1 << 20;

    public static void WriteFrame(Stream stream, ReadOnlySpan<byte> payload)
    {
        // The length and the frame's start in one write: with no send delay each write is a packet of its own
        Span<byte> head = stackalloc byte[FrameHeadBytes];
        BinaryPrimitives.WriteInt32LittleEndian(head, payload.Length);
        var first = Math.Min(payload.Length, FrameHeadBytes - sizeof(int));
        payload[..first].CopyTo(head[sizeof(int)..]);
        stream.Write(head[..(sizeof(int) + first)]);

        // The rest in slices, each with the stream's whole write timeout: a slow link that still moves is not a dead one
        for (var at = first; at < payload.Length; at += FrameSliceBytes)
            stream.Write(payload.Slice(at, Math.Min(FrameSliceBytes, payload.Length - at)));
    }

    private const int FrameHeadBytes = 1024;
    private const int FrameSliceBytes = 16 * 1024;

    /// <summary>Reads one frame, or null at end of stream, on a bad length or on a short read.</summary>
    public static byte[]? ReadFrame(Stream stream)
    {
        Span<byte> length = stackalloc byte[4];
        if (!ReadFully(stream, length))
            return null;
        var count = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (count < 1 || count > MaxPayload)
            return null;
        var payload = new byte[count];
        return ReadFully(stream, payload) ? payload : null;
    }

    private static bool ReadFully(Stream stream, Span<byte> buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = stream.Read(buffer[read..]);
            if (n <= 0)
                return false;
            read += n;
        }
        return true;
    }
}

/// <summary>Builds one framed payload: the <see cref="NetMessage"/> id first, then its fields.</summary>
public sealed class PacketWriter : IDisposable
{
    private readonly MemoryStream _stream = new();
    private readonly BinaryWriter _writer;
    private readonly WireIds? _wire;

    /// <summary>A client passes its <see cref="WireIds"/>, so every id it writes goes out in the server's numbering;
    /// the server passes none, since its ids are the wire's.</summary>
    public PacketWriter(NetMessage message, WireIds? wire = null)
    {
        _wire = wire;
        _writer = new BinaryWriter(_stream, Encoding.UTF8, leaveOpen: true);
        _writer.Write((byte)message);
    }

    public PacketWriter Write(byte value) { _writer.Write(value); return this; }
    public PacketWriter Write(ushort value) { _writer.Write(value); return this; }
    public PacketWriter Write(uint value) { _writer.Write(value); return this; }
    public PacketWriter Write(bool value) { _writer.Write(value); return this; }
    public PacketWriter Write(int value) { _writer.Write(value); return this; }
    public PacketWriter Write(float value) { _writer.Write(value); return this; }
    public PacketWriter Write(double value) { _writer.Write(value); return this; }
    public PacketWriter Write(string value) { _writer.Write(value); return this; }
    public PacketWriter Write(Vector3 value) { _writer.Write(value.X); _writer.Write(value.Y); _writer.Write(value.Z); return this; }

    /// <summary>Writes a block or item id. The one place that fixes an id's wire width: every id that travels goes
    /// through here and comes back through <see cref="PacketReader.ReadId"/>, translated to the server's numbering
    /// on a client.</summary>
    public PacketWriter WriteId(ushort id) { _writer.Write(_wire?.ContentToServer(id) ?? id); return this; }

    /// <summary>Writes a molten material id (0 = none), translated to the server's numbering on a client.</summary>
    public PacketWriter WriteMaterial(byte id) { _writer.Write(_wire?.MaterialToServer(id) ?? id); return this; }

    /// <summary>Writes a length-prefixed byte array (the chunk/column payloads).</summary>
    public PacketWriter WriteBytes(byte[] value)
    {
        _writer.Write(value.Length);
        _writer.Write(value, 0, value.Length);
        return this;
    }

    public byte[] ToArray() => _stream.ToArray();

    public void Dispose()
    {
        _writer.Dispose();
        _stream.Dispose();
    }
}

/// <summary>Reads a <see cref="PacketWriter"/> payload back, starting at its message id.</summary>
public sealed class PacketReader : IDisposable
{
    private readonly MemoryStream _stream;
    private readonly BinaryReader _reader;
    private readonly WireIds? _wire;

    /// <summary>A client passes its <see cref="WireIds"/>, so every id it reads comes back in its own numbering;
    /// the server passes none.</summary>
    public PacketReader(byte[] payload, WireIds? wire = null)
    {
        _wire = wire;
        _stream = new MemoryStream(payload, writable: false);
        _reader = new BinaryReader(_stream, Encoding.UTF8, leaveOpen: true);
    }

    public NetMessage Message => (NetMessage)_reader.ReadByte();

    public byte ReadByte() => _reader.ReadByte();
    public ushort ReadUInt16() => _reader.ReadUInt16();
    public bool ReadBool() => _reader.ReadBoolean();
    public int ReadInt() => _reader.ReadInt32();
    public float ReadFloat() => _reader.ReadSingle();
    public double ReadDouble() => _reader.ReadDouble();
    public string ReadString() => _reader.ReadString();
    public Vector3 ReadVector3() => new(_reader.ReadSingle(), _reader.ReadSingle(), _reader.ReadSingle());

    /// <summary>Reads a block or item id written by <see cref="PacketWriter.WriteId"/>, at the same width, translated
    /// to this run's numbering on a client.</summary>
    public ushort ReadId()
    {
        var id = _reader.ReadUInt16();
        return _wire?.ContentToLocal(id) ?? id;
    }

    /// <summary>Reads a molten material id written by <see cref="PacketWriter.WriteMaterial"/>.</summary>
    public byte ReadMaterial()
    {
        var id = _reader.ReadByte();
        return _wire?.MaterialToLocal(id) ?? id;
    }

    /// <summary>Reads a status effect mask (one bit per effect), with each bit moved to this run's bit for the same
    /// effect on a client.</summary>
    public uint ReadEffectMask()
    {
        var mask = _reader.ReadUInt32();
        return _wire?.EffectMaskToLocal(mask) ?? mask;
    }

    /// <summary>Reads a length-prefixed byte array written by <see cref="PacketWriter.WriteBytes"/>.</summary>
    public byte[] ReadBytes() => _reader.ReadBytes(_reader.ReadInt32());

    /// <summary>Read one length-prefixed section only after checking its advertised bound.</summary>
    public byte[] ReadBytes(int maximum)
    {
        var length = _reader.ReadInt32();
        if (length < 0 || length > maximum)
            throw new InvalidDataException("Network section exceeds its declared bound.");
        var bytes = _reader.ReadBytes(length);
        if (bytes.Length != length) throw new EndOfStreamException();
        return bytes;
    }

    public void Dispose()
    {
        _reader.Dispose();
        _stream.Dispose();
    }
}
