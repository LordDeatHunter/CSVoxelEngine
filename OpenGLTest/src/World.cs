using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using Silk.NET.Input;
using Silk.NET.Windowing;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Commands;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Wheels;
using VoxelEngine.Items;
using VoxelEngine.Lod;
using VoxelEngine.Magic;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Collapse;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Particles.Footprints;
using VoxelEngine.Particles.Garden;
using VoxelEngine.Particles.Sandworms;
using VoxelEngine.Player;
using VoxelEngine.Player.Swimming;
using VoxelEngine.Quests;
using VoxelEngine.Rendering;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Saves;
using VoxelEngine.Settings;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.Simulation.Dummies;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Igloos;
using VoxelEngine.Simulation.Museum;
using VoxelEngine.Simulation.Bells;
using VoxelEngine.Simulation.Doors;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Shrines;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Simulation.Swarms;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.Weather;
using VoxelEngine.Whips;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Dens;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.Status;
using VoxelEngine.UI;
using VoxelEngine.UI.Chest;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine;

/// <summary>
/// The world's composition root. It owns the camera, the chunk manager and its generation and
/// far-LOD workers, the simulations (drops, explosives, falling blocks, the mob managers, fluids, leaf
/// decay, saplings and the stations) and the per-job components it builds in its constructor:
/// <see cref="LocalPlayer"/>, <see cref="Strikes"/>, <see cref="Ambient"/>, <see cref="Edits"/>,
/// <see cref="LeftClick"/>, <see cref="Placer"/>, <see cref="Throws"/>,
/// <see cref="Interactions"/>, <see cref="ItemUse"/>, <see cref="RightClick"/>, <see cref="Caster"/>,
/// <see cref="Spells"/>, <see cref="Feedback"/>,
/// <see cref="ClientMirror"/>, <see cref="Persistence"/>, <see cref="Pickup"/>,
/// <see cref="Director"/> and <see cref="Renderer"/>. It runs the frame (<see cref="Update"/>, which hands a multiplayer
/// client to <see cref="UpdateClient"/> and a loading world to <see cref="UpdateLoading"/>) and
/// the lifecycle (the constructor and <see cref="SaveAndDispose"/>), and keeps the small public
/// facade the dedicated server needs. Every <see cref="Item"/> override runs its effects through
/// <see cref="WorldItemUse"/>, the one <see cref="IItemUseWorld"/> implementation, instead of
/// growing a branch in the world.
/// </summary>
public class World
{
    // How far the player can target blocks, in blocks
    public const float InteractionReach = 6.5f;

    private readonly ChunkManager _chunkManager;
    private readonly ChunkGenerationWorker _generationWorker;
    private readonly LodManager _lodManager;
    private readonly DropManager _dropManager = new();
    private readonly FallingBlockManager _falling = new();
    private readonly SlimeManager? _slimes;
    private readonly GoblinManager? _goblins;
    private readonly HellMobManager? _hellMobs;
    private readonly SkyMobManager? _skyMobs;
    private readonly WildlifeManager? _wildlife;
    private readonly CaveMobManager? _caveMobs;
    private readonly SkeletonManager? _skeletons;
    private readonly SkeletonKingManager? _kings;
    private readonly SandwormManager? _sandworms;
    private readonly GardenBossManager? _gardenBosses;
    private readonly SaplingManager _saplings = new();
    // The sapling clock's grow callback, built once: a method group allocates a delegate each time it is converted
    private Func<string, int, int, int, int, TreeGrowthResult>? _growTree;
    // The natural and hard mob caps every manager above spawns under, counted over all of them.
    private readonly MobCaps _mobCaps = new();
    private readonly FluidManager _fluidManager = new();
    private readonly LeafDecayManager _leafDecay = new();
    private readonly RandomTickManager _randomTicks;
    private readonly TreeGrowthWriter _treeGrowth = new();
    private readonly LeafParticleSystem _leaves = new();
    private readonly BlockDebrisSystem _debris = new();
    private readonly Simulation.Tapping.TapDrips _tapDrips = new();
    private readonly FallSpray? _fallSpray;
    private readonly GroundDust _dust = new();

    /// <summary>The milk running on this screen.</summary>
    internal Simulation.Milking.MilkStream MilkStream { get; } = new();

    /// <summary>The subtle footsteps of the player and the walking mobs.</summary>
    internal Footsteps Footsteps { get; } = new();

    /// <summary>The footprints those steps leave on the ground (cosmetic; none on a headless server).</summary>
    internal FootprintSystem Footprints { get; } = new();
    private readonly CampfireManager _campfires = new();
    private readonly QuernManager _querns = new();
    private readonly ChestManager _chests = new();
    private readonly WaystoneManager _waystones = new();
    private readonly KilnManager _kilns = new();
    private readonly SmithingStations _smithing = new();
    private readonly TowerManager _towers;
    private readonly CastingManager _casting = new();
    private readonly FireParticleSystem _fire = new();
    /// <summary>The free particles of fires and effects (embers, smoke, glints, a heal aura).</summary>
    internal FireParticleSystem Fire => _fire;
    // Embers and smoke over exposed lava: a separately tuned instance so a lava lake never
    // competes with campfires for spawn rate or ring slots
    private readonly FireParticleSystem _lavaFire = new(ParticleConfig.LavaEmberPerSecond,
        ParticleConfig.LavaSmokePerSecond, ParticleConfig.LavaParticleMax,
        new Vector3(0.5f, FluidState.SourceHeight, 0.5f));
    // Torch flames: a third instance with tiny, tight particles spawned exactly at each flame point
    // (Chunk.FlamePoints, already world-exact, so no spawn offset)
    private readonly FireParticleSystem _torchFire = new(ParticleConfig.TorchEmberPerSecond,
        ParticleConfig.TorchSmokePerSecond, ParticleConfig.TorchParticleMax, Vector3.Zero,
        ParticleConfig.TorchFlameJitter, ParticleConfig.TorchFlameScale, ParticleConfig.TorchWidth);

    private readonly BubbleParticleSystem _bubbles = new();

    // The glowing arcs behind swinging blades, the local player's and the remote players'; cosmetic
    private readonly SliceTrailSystem _sliceTrails = new();

    /// <summary>The lashes of every whip in hand, the local player's and the remote ones'; fed outside server mode.</summary>
    internal WhipLashes Whips { get; } = new();

    // Where edited chunks, the player and the entities are persisted; null = no
    // persistence (tests, VOXEL_SCRIPT runs, and the game until the menu attaches one)
    private readonly ChunkSaveStore? _saveStore;

    // Readiness of the chunks around the player while Loading; null for a world that starts
    // Playing (no save store)
    private WorldLoadGate? _loadGate;

    // What the first SaveAndDispose returned, so a repeated call reports the same thing
    private bool _disposeResult;

    // Trees currently toppling over after their base log was mined
    private readonly List<TopplingTree> _toppling = [];

    // Other players on this client's server (multiplayer only); empty in singleplayer.
    private readonly List<RemotePlayer> _remotePlayers = [];

    // Null on the headless path (tests), where Now runs off the summed Update deltas instead
    private readonly IWindow? _window;
    private double _headlessTime;

    // True for a dedicated server: no local player, a headless chunk manager and no far LOD.
    private readonly bool _serverMode;

    // True for a multiplayer client: no worldgen and no local simulation; chunks stream from the server.
    private readonly bool _clientMode;

    // The window clock, or the headless one: every gameplay time read goes through this
    internal double Now => _window?.Time ?? _headlessTime;

    // Every airborne projectile to draw and mirror this frame: the player's throws followed by
    // the goblins' stones, rebuilt after both updated. Drawing only - hit tests stay per owner.
    private readonly List<ThrownProjectile> _projectiles = [];

    /// <summary>Every airborne projectile this frame (the draw list above): what a server sends its clients.</summary>
    internal IReadOnlyList<ThrownProjectile> Projectiles => _projectiles;

    public Camera Camera { get; }

    /// <summary>The blocky player body: walk-swung limbs, jabbing right arm.</summary>
    public PlayerModel Player { get; } = new();

    /// <summary>The local player's survival and body: spawn settle, health, death, the body model.</summary>
    internal LocalPlayer LocalPlayer { get; }

    /// <summary>What a landed hit does to a mob: damage, shove, sparks and the floating number.</summary>
    internal MobStrikes Strikes { get; }

    /// <summary>The bone fragments a landed hit sprays (the bone-breaker blade's own and the bone charm's).</summary>
    internal BoneShrapnel Shrapnel { get; }

    /// <summary>The locusts and scarabs weapons call.</summary>
    internal SwarmManager Swarms { get; }

    /// <summary>The ambient cosmetic effects: steam, lava embers, torch flames, bubbles, splashes, blast shake.</summary>
    internal AmbientEffects Ambient { get; }

    /// <summary>The sandworm's cosmetic show and its sounds (never built on a headless server).</summary>
    internal SandwormEffects? WormEffects { get; }

    /// <summary>A defeated tower's collapse show: rubble chips, thrown blocks and the rumble (never built on a headless
    /// server).</summary>
    internal TowerCollapseEffects? CollapseEffects { get; }

    /// <summary>The blocks falling apart as they break.</summary>
    internal BlockCrumbles Crumbles { get; }

    /// <summary>The show of a garden statue breaking (never built on a headless server).</summary>
    internal StatueCrumbleEffects? StatueCrumbles { get; }

    internal FloorConqueredEffects? ConqueredEffects { get; }

    /// <summary>The slab of a burial chamber sliding shut and open (never built on a headless server).</summary>
    internal Effects.Pyramid.ChamberSealEffects? ChamberSeals { get; }

    /// <summary>The show of a defeated tower's altar dissolving the forcefield and of the tower trembling after it (never
    /// built on a headless server).</summary>
    internal Effects.Tower.TowerDomeEffects? DomeEffects { get; }

    /// <summary>The Lost Gardens' puzzles' stars, dust and scratching (never on a server).</summary>
    private readonly GardenPuzzleEffects? _puzzleEffects;

    /// <summary>The Lost Gardens' gates, vines and small keys as this side shows them (never built on a headless
    /// server).</summary>
    internal Effects.Garden.GardenEffects? GardenEffects { get; }

    /// <summary>What a player in a dungeon is told of it (<see cref="DungeonHud"/>, the server's sessions); null on a
    /// client, which has no seed to find dungeons by.</summary>
    internal Simulation.Dungeons.Readouts.DungeonReadouts? DungeonReadouts { get; }

    /// <summary>The local player's dungeon strip (never built on a headless server).</summary>
    internal Effects.Dungeons.DungeonHud? DungeonHud { get; }

    /// <summary>The Lost Gardens' root channels as this side shows them (never built on a headless server).</summary>
    internal Effects.Garden.ChannelEffects? ChannelEffects { get; }

    /// <summary>Where every component sends its sounds (played here, or queued for nearby players on a server).</summary>
    public WorldSounds Sounds { get; }

    /// <summary>Where this world's spell visuals go: drawn here, or queued for a server's broadcast.</summary>
    public WorldSpellFx SpellFx { get; }

    /// <summary>The block edit paths: breaking, felling, multiblocks, tall blocks, toppling trees, edit reports.</summary>
    internal BlockEditor Edits { get; }

    /// <summary>The left-click action: the crosshair target, mining, punch and slice, the crosshair and look-at label.</summary>
    internal LeftClickAction LeftClick { get; }

    /// <summary>Block placement: the placement edit paths, the place pop, the pick block and the last placement hit.</summary>
    internal BlockPlacer Placer { get; }

    /// <summary>Throwing: the Q-drop, the throw charge and release, and the flying thrown items.</summary>
    internal ThrowAction Throws { get; }

    /// <summary>Fishing: the lures, bites and reel minigames (authoritative worlds; a client mirrors only the lures).</summary>
    internal FishingManager Fishing { get; }

    /// <summary>Every lure out: this world's own, or a client's mirrors of the server's.</summary>
    internal IReadOnlyList<FishingLure> Lures => _clientMode ? ClientMirror.Lures.Lures : Fishing.Lures;

    /// <summary>The local player's reel minigame bar: its own game's, or the server's (null while none is up).</summary>
    internal FishingBarState? LocalFishingBar => _clientMode ? ClientMirror.FishingBar : Fishing.BarOf(LocalAnglerId);

    /// <summary>The local player's id among the anglers (0 in singleplayer, the server's id for this client).</summary>
    internal int LocalAnglerId => _clientMode ? ClientMirror.SelfId : 0;

    /// <summary>What the held rod of player <paramref name="playerId"/> shows, its hook baited with
    /// <paramref name="heldBait"/> while no lure is out (<see cref="AnglerLook.Of"/>).</summary>
    internal AnglerLook AnglerLookOf(int playerId, ushort heldBait) => AnglerLook.Of(playerId, Lures, heldBait);

    /// <summary>The station and openable right-clicks: campfire, quern, kiln, cast mold, door and trapdoor.</summary>
    internal BlockInteractions Interactions { get; }

    /// <summary>Item use: the one <see cref="IItemUseWorld"/> implementation and the use dispatcher.</summary>
    internal WorldItemUse ItemUse { get; }

    /// <summary>Structure searches running off the main thread (a map's read, <c>/locate volcano</c>), completed in
    /// <see cref="Update"/>; the teardown waits for them before the seed may change.</summary>
    internal StructureSearches Searches { get; } = new();

    /// <summary>The book scans: a held Codex Arcana studying what its holder looks at (see <see cref="Magic.Book.BookScans"/>).</summary>
    internal Magic.Book.BookScans Scans { get; }

    /// <summary>The right-click action: the station, item-use and placement chain and the timed use charge.</summary>
    internal RightClickAction RightClick { get; }

    /// <summary>Who rides what (<see cref="Player.Riding.Rides"/>).</summary>
    internal Player.Riding.Rides Rides { get; }

    /// <summary>The track and its carts (<see cref="Railway.RailwaySystem"/>).</summary>
    internal Railway.RailwaySystem Railway { get; }

    /// <summary>The wires, the networks they make and the batteries (<see cref="Electricity.ElectricitySystem"/>).</summary>
    internal Electricity.ElectricitySystem Electricity { get; }

    /// <summary>The cast seam: every staff cast, local or replayed for a server's player, passes it.</summary>
    internal SpellCaster Caster { get; }

    /// <summary>Where each caster's staff tip is (<see cref="Magic.Tip.StaffTips"/>): what every spell leaves from.</summary>
    internal Magic.Tip.StaffTips StaffTips { get; }

    /// <summary>What accepted casts do: the spell bolts in flight and the element impacts; null on a client.</summary>
    internal SpellEffects? Spells { get; }

    /// <summary>The spell circles' runtime: the cast seam of every slot that holds a circle, the forms' bodies in
    /// flight and the discovery flourish (a client only predicts and mirrors).</summary>
    internal Magic.Arcana.Casting.CircleCaster Circles { get; }

    /// <summary>The cosmetic side of casts (the cast burst and sounds, a client's preview bolts); null on a headless server.</summary>
    internal SpellFeedback? Feedback { get; }

    // The sounds each side makes from what it shows (calls, clips, hums, ropes); null on a headless server
    private readonly WorldVoices? _voices;

    /// <summary>The multiplayer client's mirror of its server: cell changes, entities, stations, health, remote players.</summary>
    internal ClientMirror ClientMirror { get; }

    /// <summary>The world's persistence: autosave, the full flush, the player and entity capture and the pending restore.</summary>
    internal WorldPersistence Persistence { get; }

    /// <summary>The per-frame drop pickup: the collectors, the drop update, crediting and the full-inventory warning.</summary>
    internal DropPickup Pickup { get; }

    /// <summary>The per-frame mob job: the mob targets, the slime and goblin updates and their damage, the blast shove and the mob list.</summary>
    internal MobDirector Director { get; }

    /// <summary>The spider dens' egg sacs and broodmothers; null on a client (whose spiders are mirrors) and without cave mobs.</summary>
    internal SpiderDenManager? Dens { get; }

    /// <summary>The training dummies the players set up; a client's are mirrors.</summary>
    internal TrainingDummies Dummies { get; }

    /// <summary>The paper nests' wasps (authoritative worlds with wildlife only).</summary>
    internal Simulation.Nests.WaspNests? WaspNests { get; }

    /// <summary>The igloos' yetis (authoritative worlds with wildlife only).</summary>
    internal IglooDwellers? Igloos { get; }

    /// <summary>The sleeping forest ents' sites, and which were slain (authoritative worlds only).</summary>
    public EntGrove? EntGrove { get; }

    /// <summary>The desert pyramids: their pharaohs, sarcophagi, traps and conquests (the world's site lock); a client's
    /// only mirrors the conquests.</summary>
    public PyramidManager Pyramids { get; }

    /// <summary>The jungle shrines: their bowls and doors, their traps and their beasts.</summary>
    public JungleShrineManager Shrines { get; }

    /// <summary>The Lost Gardens: their conquests (the other half of the site lock) and where they refuse building; a
    /// client's mirrors the ones players came near.</summary>
    public GardenManager Gardens { get; }

    /// <summary>The scenes players are taken to watch (the authoritative side runs them).</summary>
    public SceneStage Stage { get; } = new();

    /// <summary>Moves a player somewhere else for the game's own reasons (the authoritative side only).</summary>
    internal PlayerCarrier Carrier { get; }

    /// <summary>The Lost Gardens' statues: what they hold, where they look and how they crumble; a client's mirrors its
    /// server's.</summary>
    public GardenStatues Statues { get; }

    /// <summary>The Lost Gardens' puzzles at play; a client's mirror their server's.</summary>
    public GardenPuzzles Puzzles { get; }

    /// <summary>The webshot bow's temporary webs: strung and cleared where the world is authoritative, mirrored from the
    /// cells on a client; both draw them.</summary>
    internal TempWebs TempWebs { get; }

    /// <summary>A body of <paramref name="player"/> landed with its feet at <paramref name="feet"/> after a drop of
    /// <paramref name="drop"/> blocks: the egg sacs it came down on burst (<see cref="SpiderDenManager.NoteLanding"/>).</summary>
    internal void TrampleEggSacs(PlayerContext player, Vector3 feet, float drop) =>
        Dens?.NoteLanding(_chunkManager, feet, drop, cell => Edits.RemoveBlock(cell, player, predicted: false));

    private readonly List<(int X, int Y, int Z)> _padCells = [];

    /// <summary>A body of <paramref name="player"/> moved from <paramref name="previousEye"/> to <paramref name="eye"/>:
    /// a swimmer breaks the lily pads it swims through (<see cref="LilyPads.CellsToBreak"/>), each through the usual break
    /// path. Only where the world is authoritative (singleplayer, the server); a client sees the cell edits.</summary>
    internal void BreakSwumPads(PlayerContext player, Vector3 previousEye, Vector3 eye, bool swimming, bool sprinting)
    {
        _padCells.Clear();
        LilyPads.CellsToBreak(_chunkManager, previousEye, eye, swimming, sprinting, _padCells);
        foreach (var (x, y, z) in _padCells)
            Edits.RemoveBlock(new Vector3(x, y, z), player, predicted: false);
    }

    /// <summary>The world's draw: the frame's render passes in order and the HUD.</summary>
    internal WorldRenderer Renderer { get; }

    /// <summary>The player's hotbar; its selected slot decides what block placing puts down.
    /// A new survival player starts with nothing; creative mode grants from the catalog. On a
    /// server it belongs to no one: every connected player carries their own
    /// (<see cref="ServerPlayer.Inventory"/>).</summary>
    public Inventory Inventory { get; } = Inventory.Empty();

    // The selected item's name over the hotbar, fed from Inventory's selection every frame
    private readonly HotbarNameFade _hotbarName = new();

    // The hotbar's pickup pops, fed from Inventory's slots every frame (a rising count pops)
    private readonly HotbarPickupPop _hotbarPops = new();

    /// <summary>The hotbar's pickup pops and flying pickup icons, fed by <see cref="DropPickup"/>.</summary>
    internal HotbarPickupPop HotbarPops => _hotbarPops;

    /// <summary>The floating damage numbers over struck mobs (see <see cref="DamageNumberPool"/>): from
    /// landed hits in singleplayer, from snapshot health drops on a client.</summary>
    internal DamageNumberPool DamageNumbers { get; } = new(MobConfig.DamageNumberCapacity);

    /// <summary>
    /// Server mode: the connected players, owned by the server and read once a frame by the drop
    /// pickup, which credits each player's own inventory (flagging
    /// <see cref="ServerPlayer.InventoryChanged"/>). Empty, and ignored, outside server mode.
    /// </summary>
    public IReadOnlyList<ServerPlayer> ServerPlayers { get; set; } = Array.Empty<ServerPlayer>();

    /// <summary>
    /// Where chunks stream: around every connected player on a server (<see cref="ServerPlayers"/>),
    /// and around the camera otherwise - in singleplayer, on a client, and on a server while nobody
    /// is online. Refreshed every frame right before the chunk update (<see cref="UpdateFocus"/>);
    /// the chunk manager and the generation workers both read it, so chunks load around each player
    /// and unload only outside every player's radius.
    /// </summary>
    public StreamingFocus Focus { get; } = new();

    // Scratch for the server's player eyes handed to Focus, so a frame allocates nothing
    private Vector3[] _focusEyes = new Vector3[4];

    /// <summary>
    /// The save store this world writes through, or null for a storeless world. A server keeps its
    /// players' files in it (<see cref="ServerPlayerSaves"/>); the world still owns its shutdown
    /// (<see cref="SaveAndDispose"/>), so nothing may be queued after that.
    /// </summary>
    public ChunkSaveStore? SaveStore => _saveStore;

    // First-cut survival: the HP pool plus the fall state feeding it. Landings of 5+
    // blocks bill (blocks-4)*10 HP, lava burns 10 HP/s on body contact, and death
    // respawns at spawn keeping the inventory. Creative and flight are immune.
    private readonly PlayerHealth _health = new();

    /// <summary>Current HP, 0-100, drawn as 10 hearts in the HUD.</summary>
    public int Health => _health.Health;

    /// <summary>The cave biome at the local player's eye (CB-3), which the frame lighting eases its cave
    /// atmosphere toward: computed in singleplayer, mirrored from the server on a client.</summary>
    internal CaveBiome EyeCaveBiome => LocalPlayer.EyeCaveBiome;

    /// <summary>The surface biome under the local player's eye, whose own air the frame lighting eases toward:
    /// computed in singleplayer, mirrored from the server on a client.</summary>
    internal Biome EyeSurfaceBiome => LocalPlayer.EyeSurfaceBiome;

    /// <summary>The world's weather: the seeded cycle (and any <c>/weather</c> hold) where this world is
    /// authoritative, the server's reports on a client (<see cref="WeatherClock.Mirror"/>).</summary>
    public WeatherClock Weather { get; } = new(WorldGenerationConfig.Seed);

    /// <summary>The weather at the lighting clock.</summary>
    public WeatherState WeatherNow => Weather.At(LightingTime);

    /// <summary>The air under water as a share of a full lung, 0..1; the HUD's bubbles.</summary>
    public float AirShare => _health.Breath.Fraction;

    /// <summary>The local player's mana pool (what a waystone trip needs over half of).</summary>
    public PlayerMana Mana => _health.Mana;

    /// <summary>The HUD toast line (the day change, a first pickup, a full inventory), drawn while
    /// its alpha is above zero.</summary>
    public HudToast Toast { get; } = new();

    /// <summary>Tells the player what is new in their Field Guide.</summary>
    internal UI.Guide.DiscoveryNotices Discoveries { get; } = new();

    /// <summary>The structure the local player's book outlines in the world, seen by them alone and only while a book is
    /// held.</summary>
    internal Interaction.Ghosts.MultiblockGhost Ghost { get; } = new();

    /// <summary>The big machine the local player picked in the crafting list and has yet to set down.</summary>
    internal Interaction.Ghosts.SiteGhost SiteGhost { get; } = new();

    /// <summary>The bottom-right "+N (total)" rows of recent pickups.</summary>
    public PickupFeed PickupFeed { get; } = new();

    // The crosshair's hit marker, shown where the hit-stop is requested
    // (LeftClickAction.UpdatePunch/UpdateSlice)
    private readonly HitMarker _hitMarker = new();

    /// <summary>
    /// Credits up to <paramref name="count"/> of an item to this world's inventory (the creative grants
    /// and the /give command), toasting a first find like a pickup does, and returns the amount accepted.
    /// </summary>
    public int CreditItem(ushort id, int count)
    {
        var known = Inventory.Knows(id);
        var before = Inventory.CountFor(id);
        if (!Inventory.Add(id, count)) return 0;
        var total = Inventory.CountFor(id);
        var credited = total - before;
        Pickup.ShowOwn(new PickupNote(id, credited, total, !known, null));
        return credited;
    }

    /// <summary>Where the world is in its lifecycle (see <see cref="WorldPhase"/>).</summary>
    public WorldPhase Phase { get; private set; }

    /// <summary>Whether the full game runs: input, physics, mobs, fluids and autosave.</summary>
    public bool IsPlaying => Phase == WorldPhase.Playing;

    /// <summary>False only while the world is still <see cref="WorldPhase.Loading"/>.</summary>
    public bool IsLoaded => Phase != WorldPhase.Loading;

    /// <summary>How far loading got, 0..1 and never decreasing; 1 for a world that never loaded.</summary>
    public float LoadProgress => _loadGate?.Progress ?? 1f;

    /// <summary>
    /// True when the world started playing because <see cref="StreamingConfig.LoadTimeoutSeconds"/>
    /// ran out rather than because its ready sphere was meshed. A loading screen can report it; the
    /// lifecycle tests assert it stays false.
    /// </summary>
    public bool LoadTimedOut => _loadGate?.TimedOut ?? false;

    /// <summary>Live item drops lying in (or flying through) the world.</summary>
    public IReadOnlyList<ItemDrop> Drops => _dropManager.Drops;

    /// <summary>Whatever has a fuse burning, a client's copies of the server's included.</summary>
    public ExplosionManager Explosions { get; } = new();

    /// <summary>How the blasts and lit fuses look and sound; on a server, the blasts to send.</summary>
    internal ExplosiveEffects ExplosiveEffects { get; }
    private readonly BlastHarm _blastHarm;

    /// <summary>Live falling sand/gravel cubes.</summary>
    public IReadOnlyList<FallingBlock> Falling => _falling.Falling;

    /// <summary>Live slimes, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Slime> Slimes => _slimes?.Slimes ?? [];

    /// <summary>Live goblins, feeding the entity, shadow and mirror passes.</summary>
    public IReadOnlyList<Goblin> Goblins => _goblins?.Goblins ?? [];

    /// <summary>Live hell mobs (brutes and casters), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<HellMob> HellMobs => _hellMobs?.Mobs ?? [];

    /// <summary>Live sky mobs (galeraptors and cloud golems), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<SkyMob> SkyMobs => _skyMobs?.Mobs ?? [];

    /// <summary>Live animals of the wild (deer and boars), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Animal> Wildlife => _wildlife?.Mobs ?? [];

    /// <summary>A noise that carries <paramref name="radius"/> blocks, for the animals that listen
    /// (<see cref="WildlifeManager.Hear"/>). Authoritative side.</summary>
    internal void MakeNoise(Vector3 at, float radius)
    {
        if (!_clientMode) _wildlife?.Hear(at, radius);
    }

    /// <summary>The venom spitters' puddles on the ground (authoritative worlds), for their looks.</summary>
    internal IReadOnlyList<(Vector3 Center, float Left, float Pulse)> VenomPuddles => _wildlife?.Puddles ?? [];

    /// <summary>Live cave mobs (shardlings, sporelings and magmaborn), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<CaveMob> CaveMobs => _caveMobs?.Mobs ?? [];

    /// <summary>The Lost Garden's room mobs: the dungeon raises them through it, a client mirrors them in it.</summary>
    internal GardenMobManager GardenMobs { get; }

    /// <summary>Live tower skeletons, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Skeleton> Skeletons => _skeletons?.Mobs ?? [];

    /// <summary>Live Skeleton Kings (the battle towers' bosses), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<SkeletonKing> SkeletonKings => _kings?.Mobs ?? [];

    /// <summary>The Skeleton King manager, or null without its content (the tests' and the altar's seam).</summary>
    internal SkeletonKingManager? SkeletonKingManager => _kings;

    /// <summary>The Lost Garden's live bosses, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<GardenBoss> GardenBosses => _gardenBosses?.Mobs ?? [];

    /// <summary>The garden bosses' manager, or null without their content (the garden's and the tests' seam).</summary>
    internal GardenBossManager? GardenBossManager => _gardenBosses;

    /// <summary>The forest ents near anybody, asleep as trees or fighting, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<ForestEnt> ForestEnts => ForestEntManager?.Mobs ?? [];

    /// <summary>The forest ents' manager, or null without their content.</summary>
    internal ForestEntManager? ForestEntManager { get; }

    /// <summary>The live sandworm boss, if any (plus one playing its death), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Sandworm> Sandworms => _sandworms?.Worms ?? [];

    /// <summary>The pools of quicksand the sandworm left.</summary>
    internal IReadOnlyList<QuicksandPool> Quicksand => _sandworms?.Quicksand ?? [];

    // Every live mob of every kind, rebuilt once a frame after the mob managers ran
    // (MobDirector.RefreshMobs), so punch, slice, thrown items and healthbars target them all.
    private readonly List<Mob> _mobs = [];

    /// <summary>Every live mob (slimes, goblins), feeding targeting and the healthbars.</summary>
    public IReadOnlyList<Mob> Mobs => _mobs;

    /// <summary>The frame's dynamic lights, including active held items (<see cref="AmbientEffects.LightCells"/>).</summary>
    public IReadOnlyList<VoxelEngine.Effects.Lighting.FireLight> FireCells => Ambient.LightCells;

    /// <summary>
    /// Builds the world and starts its chunk-generation and LOD workers. With a
    /// <paramref name="saveStore"/>, edited chunks are snapshotted to it on unload and on autosave,
    /// restored from it when they stream back in, and the saved player (<see cref="PlayerSaveCodec.FileName"/>: pose, modes, health, inventory) is
    /// applied before the workers start, so they stream around the restored position; the saved mobs
    /// and drops (<see cref="EntitySaveCodec.FileName"/>) are spawned once loading finishes, each
    /// as soon as its chunk is loaded (<see cref="WorldPersistence.RestorePendingEntities"/>). A
    /// world with a store starts <see cref="WorldPhase.Loading"/>; null (the default) keeps the old
    /// regenerate-and-forget behavior and starts <see cref="WorldPhase.Playing"/> at once.
    /// The World owns a supplied store from construction onward: failed construction stops its
    /// workers before shutting the store down, without writing a replacement player save.
    /// </summary>
    /// <remarks>
    /// Passing null for <paramref name="gl"/>, the three pools, <paramref name="window"/> and
    /// <paramref name="input"/> is the headless path the tests use: the camera takes no input and
    /// the clock runs off the summed <see cref="Update"/> deltas.
    /// <para>
    /// The constructor registers the world as live (<see cref="WorldSeed.BeginWorld"/>), so
    /// <see cref="WorldSeed.Apply(int, WorldGenProfile)"/> refuses to run from here on: its worker threads read the
    /// worldgen statics unsynchronized. <see cref="SaveAndDispose"/> is the teardown; it stops the
    /// workers and calls <see cref="WorldSeed.EndWorld"/> last. A constructor that throws stops what
    /// it started, closes its store and ends the world itself when workers joined.
    /// </para>
    /// <para>
    /// <paramref name="spawn"/> is the eye to start at, which a multiplayer client passes from the
    /// server hello; null means the worldgen spawn (<c>VOXEL_SPAWN</c>, else the surface at the
    /// origin), except in client mode, where it means <see cref="Camera.PlaceholderSpawn"/>, since a
    /// client never reads worldgen.
    /// </para>
    /// <para>
    /// <paramref name="worldSource"/> is where the terrain comes from: the blocks of every chunk the
    /// save store does not hold and the column data the fluid wake, the spawn
    /// settle, the mob spawn ring and the far LOD read (<see cref="ChunkManager.WorldSource"/>, and
    /// the mesher's <see cref="ChunkManager.ColumnSource"/>). A server passes the world's source
    /// (an imported map, say); null means worldgen, which leaves both manager defaults untouched.
    /// </para>
    /// </remarks>
    public World(GL gl, ChunkGeometryPool opaqueGeometry, ChunkGeometryPool translucentGeometry,
        ChunkGeometryPool lodGeometry, IWindow window, IInputContext input, SfxManager? sfx = null,
        ChunkSaveStore? saveStore = null, bool serverMode = false, bool clientMode = false,
        Vector3? spawn = null, IWorldSource? worldSource = null)
    {
        ChunkGenerationWorker? generationWorker = null;
        LodManager? lodManager = null;
        var worldBegan = false;
        try
        {
            WorldSeed.BeginWorld();
            worldBegan = true;
            if (saveStore != null) WithheldDenSave.Load(saveStore);
            _window = window;
            _saveStore = saveStore;
            Sounds = new WorldSounds(sfx, serverMode);
            SpellFx = new WorldSpellFx(serverMode, fx => Feedback?.Play(fx));
            _serverMode = serverMode;
            _clientMode = clientMode;
            Fires.Journals = serverMode;
            // Water on a fire hisses for everyone near (a client hears the server's)
            if (!clientMode)
                Fires.Ended = (x, y, z, end) =>
                {
                    if (end == Simulation.Fire.FireEnd.Doused)
                        Sounds.PlayAt(SfxLibrary.QuenchGroup, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
                };
            _randomTicks = new RandomTickManager(_dropManager, _fluidManager, _leafDecay, _falling);
            // A saved pose replaces any start, and searching the worldgen spawn computes a whole terrain column
            var savedPlayer = PlayerSaveReader.Read(saveStore, PlayerSaveCodec.FileName);
            if (savedPlayer?.Position is { Length: 3 } saved) spawn = new Vector3(saved[0], saved[1], saved[2]);
            // A client never searches the worldgen spawn: it has no terrain of its own, so it
            // starts at the server's spawn (or a fixed placeholder until one is known).
            Camera = new Camera(window, input, clientMode ? spawn ?? Camera.PlaceholderSpawn : spawn);
            // A server's camera is nobody, so no effect may land on it; a client's carries the mirror
            if (!serverMode)
            {
                Camera.Effects = _health.Effects;
                Camera.Stamina = _health.Stamina;
                Camera.Guard = _health.Guard;
            }
            Camera.Healer = amount => _health.Heal(amount);
            _health.Spared = () => Camera.InScene;
            Camera.Chiller = amount => _health.Chill(amount);
            LocalPlayer = new LocalPlayer(this, _health, _dust, _debris, _mobs, serverMode, clientMode);
            if (!serverMode) Footsteps.FootfallTaken += Footprints.Spawn;
            if (savedPlayer != null)
                LocalPlayer.ApplySavedPlayer(savedPlayer);
            LocalPlayer.BindQuests();
            EntitySaveData? savedEntities = null;
            StationSaveData? savedStations = null;
            if (saveStore != null)
            {
                // Held until the Loading -> Playing flip, then spawned as their chunks load
                savedEntities = EntitySaveReader.Read(saveStore);
                savedStations = StationSaveReader.Read(saveStore);
            }
            LocalPlayer.RecordSpawn();
            _chunkManager = new ChunkManager(gl, opaqueGeometry, translucentGeometry, saveStore);
            if (worldSource != null)
            {
                // Before any worker starts (Thread.Start publishes both): the source fills the
                // chunks and is also what the mesher, the fluid surface query and a server's
                // column answers read per chunk column
                _chunkManager.WorldSource = worldSource;
                _chunkManager.ColumnSource = worldSource;
            }
            // A server never draws: its mesh builds stop at the light, and nothing is uploaded to pools it does not have.
            _chunkManager.Headless = serverMode;
            _chunkManager.BuildsLightOnly = serverMode;
            // The burning stations keep mob spawns off the ground they light (MobSpawner.IsLitByManMadeLight)
            _chunkManager.Burning = Fires;
            _chunkManager.Campfires = _campfires;
            _chunkManager.HazardSearches = new HazardBudget();
            _chunkManager.ManMadePointLights = new StationPointLights(_campfires, _kilns, _smithing);
            if (serverMode)
            {
                // No local player on a server: hover the camera (creative and flying, so mobs
                // cannot hurt it and gravity cannot drop it) at the spawn focus so chunk streaming
                // follows it and has a stable target until real players connect.
                Camera.RestoreState(Camera.Position, Camera.Yaw, Camera.Pitch, creative: true, flying: true);
            }
            if (clientMode)
            {
                // A client starts at the server's spawn (the spawn argument), so its own worldgen
                // spawn search never runs - which would compute columns the server owns.
                LocalPlayer.MarkSpawnSettled();
                // Nor does it tick fluids or leaf decay (the server's broadcast carries both), so
                // the edit paths' scheduling would only pile up cells nothing ever drains.
                _fluidManager.Enabled = false;
                _leafDecay.Enabled = false;
            }
            // Seeded before the workers start, so they generate around the spawn from the first
            // scan rather than idling until the first frame publishes a focus
            UpdateFocus();
            generationWorker = _generationWorker = new ChunkGenerationWorker(_chunkManager, Focus);
            lodManager = _lodManager = new LodManager(lodGeometry);
            _lodManager.WorldSource = _chunkManager.WorldSource;
            if (EntityRegistry.TryGet("slime") is { } slimeType)
                _slimes = new SlimeManager(slimeType, _mobCaps);
            if (EntityRegistry.TryGet("goblin") is { } goblinType)
                _goblins = new GoblinManager(goblinType, _mobCaps);
            var bruteType = EntityRegistry.TryGet(Hellbrute.EntityName);
            var casterType = EntityRegistry.TryGet(Cinderwitch.EntityName);
            if (bruteType != null || casterType != null)
                _hellMobs = new HellMobManager(bruteType, casterType, _mobCaps);
            var flyerType = EntityRegistry.TryGet(Galeraptor.EntityName);
            var golemType = EntityRegistry.TryGet(Cloudgolem.EntityName);
            if (flyerType != null || golemType != null)
                _skyMobs = new SkyMobManager(flyerType, golemType, _mobCaps);
            var animalTypes = new List<EntityType>();
            foreach (var name in WildlifeSpecies.Names)
                if (EntityRegistry.TryGet(name) is { } animalType) animalTypes.Add(animalType);
            if (animalTypes.Count > 0)
                _wildlife = new WildlifeManager(animalTypes, _mobCaps, _mobs) { ShowEffect = SpellFx.Emit };
            var shardlingType = EntityRegistry.TryGet(Shardling.EntityName);
            var sporelingType = EntityRegistry.TryGet(Sporeling.EntityName);
            var magmabornType = EntityRegistry.TryGet(Magmaborn.EntityName);
            var spiderType = EntityRegistry.TryGet(Spider.EntityName);
            var broodmotherType = EntityRegistry.TryGet(Spider.BroodmotherEntityName);
            var spiderlingType = EntityRegistry.TryGet(Spider.SpiderlingEntityName);
            var scorpionType = EntityRegistry.TryGet(Scorpion.EntityName);
            var cinderKnightType = EntityRegistry.TryGet(CinderKnight.EntityName);
            var ashcallerType = EntityRegistry.TryGet(Ashcaller.EntityName);
            var elementalType = EntityRegistry.TryGet(MagmaElemental.EntityName);
            var mummyType = EntityRegistry.TryGet(Mummy.EntityName);
            var pharaohType = EntityRegistry.TryGet(Pharaoh.EntityName);
            if (shardlingType != null || sporelingType != null || magmabornType != null || spiderType != null
                || broodmotherType != null || scorpionType != null || cinderKnightType != null || ashcallerType != null
                || elementalType != null || spiderlingType != null || mummyType != null || pharaohType != null)
                _caveMobs = new CaveMobManager(shardlingType, sporelingType, magmabornType, _mobCaps, spiderType,
                    broodmotherType, scorpionType, cinderKnightType, ashcallerType, elementalType, spiderlingType,
                    mummyType, pharaohType);
            GardenMobs = new GardenMobManager(_chunkManager, EntityRegistry.TryGet, _mobCaps);
            if (EntityRegistry.TryGet(Skeleton.EntityName) is { } skeletonType)
                _skeletons = new SkeletonManager(skeletonType, _mobCaps, EntityRegistry.TryGet(Skeleton.WarriorEntityName));
            if (EntityRegistry.TryGet(SkeletonKing.EntityName) is { } kingType)
                _kings = new SkeletonKingManager(kingType, _mobCaps);
            if (EntityRegistry.TryGet(Sandworm.EntityName) is { } wormType)
                _sandworms = new SandwormManager(wormType, _mobCaps)
                {
                    ServesClients = serverMode, SummonScarab = at => _wildlife?.SummonScarab(at),
                };
            var bloomType = EntityRegistry.TryGet(OldBloom.EntityName);
            var stagType = EntityRegistry.TryGet(AntleredOne.EntityName);
            if (bloomType != null || stagType != null)
                _gardenBosses = new GardenBossManager(bloomType, stagType, _mobCaps);
            if (EntityRegistry.TryGet(ForestEnt.EntityName) is { } entType)
                ForestEntManager = new ForestEntManager(entType, _mobCaps);
            // The per-job components: each only stores its references here and reads this world lazily
            Strikes = new MobStrikes(this, _debris, Sounds, serverMode);
            FluidPipes = new FluidPipeManager(_kilns, _casting, _smithing.CokeOvens);
            Pedestals = new MuseumPedestals(_chunkManager, _fluidManager);
            if (!serverMode) Pedestals.BoneSet = (pedestal, part) => PedestalDust.Shake(_debris, pedestal, part);
            Power = new PowerManager(cell => SteamSupply.Steams(_chunkManager, _kilns, cell,
                at => FluidPipes.SuppliesWater(_chunkManager, at)), motor: cell => Electricity?.Networks.ShareAt(cell) ?? 0f);
            _kilns.ElectricShare = cell => Electricity?.Networks.ShareAt(cell) ?? 0f;
            // A trip hammer's stroke is a hand's hammer hit on the work station under it, its gap the stroke's own length;
            // with nothing picked it works the station's last result again, so a piped station keeps making it
            Machines = new MachineManager(cell => FluidPipes.SuppliesWater(_chunkManager, cell),
                (cell, gap) => Interactions?.WorkStationHit(new Vector3(cell.X, cell.Y - 1, cell.Z), gap, gap, null,
                    machine: true),
                cell => _smithing.WorkStations.StateAt(cell.X, cell.Y - 1, cell.Z)?.MachineWorkable != null);
            // A pipe tracks a station nobody touched yet as its first right-click would (Interactions is built below)
            Pipes = new PipeManager(new StationPorts(_kilns, _smithing, _campfires, _querns, _casting,
                cell => Interactions?.TrackStationAt(cell), Works));
            // What a quern, a work station or a stump throws out as it finishes goes into the pipes against it first
            StationOutput = new StationOutput(_chunkManager, _chests, Pipes, Machines);
            if (!clientMode) _querns.Output = StationOutput;
            Shrapnel = new BoneShrapnel(this, _chunkManager, _debris, serverMode);
            Swarms = new SwarmManager(this, _chunkManager, clientMode);
            Ambient = new AmbientEffects(this, _chunkManager, _fire, _torchFire, _bubbles, _debris, _dropManager,
                _falling, Explosions, _mobs, _projectiles, serverMode, _campfires, _kilns, _goblins);
            if (!serverMode) _fallSpray = new FallSpray(_chunkManager, _fire, Sounds);
            if (!serverMode)
                WormEffects = new SandwormEffects(this, _debris, _chunkManager, Ambient.Heave, Ambient.Sprites);
            _dropManager.InstanceLoot = (id, cell) => Lanterns.DropRemoved(id, cell, _dropManager)
                                                        || Electricity!.Batteries.DropRemoved(id, cell, _dropManager)
                                                        || _smithing.Barrels.DropRemoved(id, cell, _dropManager);
            _dropManager.UpgradeLoot = (id, cell, state, upgrade) => Interactions?.Upgrades.TakeLoot(id, cell, state, upgrade);
            Crumbles = new BlockCrumbles(_chunkManager, _debris, () => Camera.Position, serverMode);
            Explosions.Crumbles = Crumbles;
            Explosions.Bodies = _mobs;
            Explosions.Barrels = _smithing.Barrels;
            ExplosiveEffects = new ExplosiveEffects(this, _fire, _debris, serverMode);
            _blastHarm = new BlastHarm(this, serverMode);
            Edits = new BlockEditor(this, _chunkManager, _debris, _dropManager, _campfires, _querns, _kilns, _casting,
                _fluidManager, _leafDecay, _leaves, _falling, _toppling, clientMode, serverMode);
            if (!clientMode)
            {
                _falling.PopUnsupported = Edits.PopUnsupportedAt;
                _falling.Strike = new FallingBlockStrikes(this, serverMode).Strike;
            }
            // Built before the persistence, whose constructor restores the stations (towers included)
            _towers = new TowerManager(clientMode ? null : new TowerBlockWriter(_chunkManager, _fluidManager, _leafDecay,
                _falling, Edits.PopUnsupportedAt,
                spillChest: (x, y, z, profile, state) => _chests.NotifyBlockRemoved(x, y, z, profile, state, _dropManager),
                replaced: (x, y, z, before, after) => CollapseEffects?.OnCellChanged(x, y, z, before, after)), stage: Stage);
            // The pyramids' own writer (its own frame budget); the conquests are the site lock on every world
            Carrier = new PlayerCarrier(this);
            Pyramids = new PyramidManager(clientMode ? null : new TowerBlockWriter(_chunkManager, _fluidManager, _leafDecay,
                _falling, Edits.PopUnsupportedAt,
                replaced: (x, y, z, before, after) => ChamberSeals?.OnCellChanged(x, y, z, before, after)), _caveMobs)
            {
                FightHooks = new PharaohFightHooks(Stage, Carrier.Carry, (group, at) => Sounds.PlayAt(group, at)),
            };
            Gardens = new GardenManager(clientMode ? null : new TowerBlockWriter(_chunkManager, _fluidManager, _leafDecay,
                _falling, Edits.PopUnsupportedAt), Stage);
            Statues = new GardenStatues(Gardens, _chunkManager, clientMode ? null : new TowerBlockWriter(_chunkManager,
                _fluidManager, _leafDecay, _falling, Edits.PopUnsupportedAt,
                replaced: (x, y, z, before, after) => StatueCrumbles?.OnCellChanged(x, y, z, before, after)));
            Shrines = new JungleShrineManager(clientMode ? null : new TowerBlockWriter(_chunkManager, _fluidManager, _leafDecay,
                _falling, Edits.PopUnsupportedAt), _caveMobs, _wildlife) { PlaySound = (group, at) => Sounds.PlayAt(group, at) };
            _chunkManager.SiteLock = SiteLocks.Of(Pyramids, Gardens, Shrines, mirrored: clientMode);
            _chunkManager.ChestLock = SiteLocks.ChestsOf(_towers, Pyramids, Gardens);
            Puzzles = new GardenPuzzles(Gardens, _chunkManager, Sounds, clientMode ? null : new TowerBlockWriter(_chunkManager,
                _fluidManager, _leafDecay, _falling, Edits.PopUnsupportedAt), Statues)
            {
                RoomsOf = static record => record.Progress,
                SpawnDrop = (item, at) => _dropManager.SpawnAt(item, at),
            };
            if (Gardens.Fights is { } fights)
            {
                fights.SpawnMob = GardenMobs.TrySpawnAwake;
                fights.LivingMobs = () => GardenMobs.Mobs;
            }
            GardenLife.Connect(Gardens, GardenMobs, _gardenBosses, _chunkManager);
            if (_caveMobs != null && !clientMode) _caveMobs.SummonGuards = Pyramids.SummonGuards;
            if (!serverMode)
                CollapseEffects = new TowerCollapseEffects(Camera, _debris, _chunkManager, _towers);
            if (!serverMode)
                StatueCrumbles = new StatueCrumbleEffects(Camera, _debris, _chunkManager, Statues);
            if (!serverMode)
            {
                ConqueredEffects = new FloorConqueredEffects(Camera, _towers, Sounds);
                ChamberSeals = new Effects.Pyramid.ChamberSealEffects(Camera, _debris, _chunkManager);
                DomeEffects = new Effects.Tower.TowerDomeEffects(Camera, _towers, Sounds, _fire,
                    new Effects.Tower.TowerTremorEffects(Camera, _towers, _chunkManager, Sounds, _fire, _debris, () => LightingTime));
                _puzzleEffects = new GardenPuzzleEffects(this, _chunkManager, _fire, _debris);
                GardenEffects = new Effects.Garden.GardenEffects(Camera, _chunkManager, Gardens, Sounds, _fire, _leaves,
                    () => LocalAnglerId, at => DungeonHud?.Strip.FlyKey(at));
                ChannelEffects = new Effects.Garden.ChannelEffects(this, _chunkManager, _fire, _debris, _leaves);
                Gardens.Shown += GardenEffects.Play;
                Stage.Watching += (_, shots) => Camera.Scene.Show(shots);
            }
            // The temporary webs, and the dens' living side (authoritative only); built before the persistence, which
            // restores the webs still standing and the broodmothers' deaths
            TempWebs = new TempWebs(_chunkManager, clientMode ? null : _fluidManager, !clientMode)
            {
                Refused = Gardens.RefusesPlacing,
            };
            if (_caveMobs != null && !clientMode)
            {
                Dens = new SpiderDenManager(_caveMobs, _mobCaps);
                _caveMobs.InDen = static point => SpiderDenSites.TryFindAt(point, out _);
            }
            if (_wildlife is { } wildlife && !clientMode)
            {
                wildlife.Trample = new Simulation.Dinosaurs.TRexTrample(Edits);
                Igloos = new IglooDwellers(at => wildlife.Spawn(Yeti.EntityName, at), () => wildlife.Mobs);
                WaspNests = new Simulation.Nests.WaspNests(wildlife.LetOutWasp, () => wildlife.Mobs,
                    (x, y, z) => _campfires.IsLit(x, y, z) || Fires.IsBurning(x, y, z));
            }
            if (ForestEntManager is { } ents && !clientMode) EntGrove = new EntGrove(ents);
            if (!clientMode) DungeonReadouts = Simulation.Dungeons.Readouts.DungeonReadouts.Of(this, _caveMobs);
            if (!serverMode) DungeonHud = new Effects.Dungeons.DungeonHud(Camera, DungeonReadouts);
            Dummies = new TrainingDummies(this, _chunkManager, serverMode);
            LeftClick = new LeftClickAction(this, _chunkManager, _debris, _leaves, _hitMarker, _mobs, clientMode);
            Placer = new BlockPlacer(this, _chunkManager, _falling, _querns, _fluidManager, _leafDecay, _debris,
                clientMode, serverMode);
            Wheels = new WheelEdits(this, _chunkManager, _falling, _fluidManager, _leafDecay, _dropManager, clientMode);
            Throws = new ThrowAction(this, _chunkManager, _dropManager, _goblins, _hellMobs, _caveMobs, _skeletons, _kings,
                _sandworms, _wildlife, _mobs, _projectiles, clientMode, serverMode ? null : _leaves, _skyMobs);
            DoorSwings = new DoorSwings(_chunkManager);
            BellSwings = new BellSwings(_chunkManager);
            Fishing = new FishingManager(FlagInventoryChanged);
            Interactions = new BlockInteractions(this, _chunkManager, _dropManager, _campfires, _querns, _kilns,
                _casting, _fluidManager, _leafDecay);
            ItemUse = new WorldItemUse(this, _chunkManager, _dropManager, _fluidManager, _leafDecay, _falling,
                Explosions, _campfires, _kilns, _health, _hotbarPops, _debris, clientMode, serverMode);
            Scans = new Magic.Book.BookScans(this);
            RightClick = new RightClickAction(this, clientMode);
            Rides = new Player.Riding.Rides(this, clientMode, serverMode);
            Railway = new Railway.RailwaySystem(this, _chunkManager, Power, clientMode, serverMode);
            Electricity = new Electricity.ElectricitySystem(this, _chunkManager, Power, _kilns, clientMode, serverMode);
            RightClick.Taming.Mount = Rides.TryMount;
            if (_wildlife != null) _wildlife.RiderStrike = Rides.StrikeForRider;
            Caster = new SpellCaster(this, clientMode);
            StaffTips = new Magic.Tip.StaffTips(this);
            ClientMirror = new ClientMirror(this, _chunkManager, _dropManager, Explosions, _falling, _slimes, _goblins, _hellMobs,
                _skyMobs, _wildlife, _caveMobs, _skeletons, _kings, _sandworms, _gardenBosses, _campfires, _querns, _kilns, _casting, _debris, _health, _remotePlayers, clientMode, serverMode);
            Persistence = new WorldPersistence(this, saveStore, _chunkManager, _dropManager, _slimes, _goblins, _hellMobs, _skyMobs, _wildlife, _caveMobs, _skeletons,
                _kings, _sandworms, _health, serverMode, savedPlayer, savedEntities, _campfires, _querns, _kilns, _casting, savedStations,
                new InFlightSaves(Explosions, _falling, Throws.Thrown, _toppling));
            // A tamed animal out of every player's play is set aside whole, never faded (a client mirrors only)
            if (!clientMode && _wildlife != null)
            {
                _wildlife.ParkTamed = Persistence.Park;
                _wildlife.CatchUp.Recall = (key, at) => Persistence.RecallParked(key, at, companionsOnly: true);
            }
            Pickup = new DropPickup(this, _dropManager, _chunkManager, _goblins, _fire, serverMode, clientMode);
            WaystoneTravel = new WaystoneTravel(Camera, LocalPlayer, _chunkManager);
            // Status effects convert cells only where the world is authoritative: a client's effects
            // are mirrors, and the server's writes reach it through the journal
            var statusBlocks = clientMode
                ? null
                : new StatusEffectBlockWriter(_chunkManager, _fluidManager, _leafDecay, _falling) { Fires = Fires, FireHost = FireHost };
            Director = new MobDirector(this, _chunkManager, _dropManager, _slimes, _goblins, _hellMobs, _skyMobs, _caveMobs, _skeletons, _kings, _sandworms, _gardenBosses,
                _debris, serverMode ? null : _fire, _health, _mobs, serverMode, clientMode, statusBlocks, _campfires,
                _mobCaps, _wildlife);
            Spells = statusBlocks == null
                ? null
                : new SpellEffects(this, _chunkManager, statusBlocks, ItemUse, _debris, serverMode);
            if (Spells != null) Caster.Effect = Spells.Cast;
            Feedback = serverMode ? null : new SpellFeedback(this, _chunkManager, _debris, clientMode);
            if (Feedback != null) Caster.Feedback = Feedback.OnCast;
            Circles = new Magic.Arcana.Casting.CircleCaster(this, _chunkManager, statusBlocks, clientMode);
            if (Feedback != null) Circles.Feedback = Feedback.OnCircleCast;
            // Singleplayer shows its own discovery; a server tells the caster's client (GameServer)
            Circles.Discovered = (caster, reading) =>
            {
                if (caster.Camera != null) Circles.Flourish.Show(reading);
            };
            Circles.Flourish.Shown = _ => Sounds.Play(SfxLibrary.QuestCompleteGroup);
            // The ambient calls are each side's own; a slime's hop is the simulation's, so a client hears the server's
            _voices = serverMode ? null : new WorldVoices(this);
            WorldSoundHooks.Wire(Sounds, serverMode, clientMode, ChestLids, DoorSwings, BellSwings, Explosions, _slimes, _wildlife, _querns,
                _smithing.Bellows);
            Renderer = new WorldRenderer(this, _window, _chunkManager, _lodManager, _dropManager, Explosions, _falling,
                _goblins, _campfires, _querns, _kilns, _casting, _toppling, _projectiles, _remotePlayers, _debris,
                _leaves, _fire, _lavaFire, _torchFire, _bubbles, _sliceTrails, _health, _hotbarName, _hotbarPops);

            // A store means a real world opened from (or created into) a save: it streams first and
            // plays once the chunks around the player are there. Larger, still bounded budgets
            // speed the stream up without letting any one frame spike.
            Phase = saveStore != null ? WorldPhase.Loading : WorldPhase.Playing;
            if (Phase == WorldPhase.Loading)
            {
                _loadGate = new WorldLoadGate(StreamingConfig.LoadReadyRadiusChunks,
                    StreamingConfig.LoadTimeoutSeconds);
                _chunkManager.MeshUploadBudget = StreamingConfig.LoadingMeshUploadsPerFrame;
                _chunkManager.DirtyStartBudget = StreamingConfig.LoadingDirtyChunksPerFrame;
                _lodManager.UploadBudget = StreamingConfig.LoadingLodUploadsPerFrame;
                Camera.SuppressLook = true;
            }

            // The chop damage of natural trunks, before any chunk meshes so the first meshes already show it;
            // a client's come from its server instead (BlockDamageCodec)
            if (!clientMode)
                if (WoodDamageSaveReader.Read(_saveStore) is { } savedDamage)
                    _chunkManager.ChopDamage.Import(savedDamage);

            // A client never generates: its chunks stream from the server (ClientChunkStreamer).
            if (!clientMode)
                _generationWorker.Start();
            // A server never renders the far LOD, so it does not start the LodGen threads. A client
            // gets its far LOD from the server (S2), so it starts none either.
            // A source without a far LOD (a void test world) starts none either.
            if (!clientMode && _chunkManager.WorldSource.DrawsFarLod)
                _lodManager.StartScanning(_chunkManager, Focus, () => _generationWorker.NearRingComplete,
                    _saveStore?.WorldDirectory);
            if (!serverMode && !clientMode && _chunkManager.WorldSource.DrawsFarLod)
                _lodManager.Start(Camera);
            else if (clientMode)
                _lodManager.BindCamera(Camera);
            Director.RefreshMobs();
        }
        catch
        {
            // Nothing else will ever tear this world down, so stop what was started and end it
            // here; a worker that outlived its join keeps the seed locked instead.
            var joined = (generationWorker?.Stop() ?? true) & (lodManager?.Stop() ?? true);
            Camera?.Detach();
            if (joined)
            {
                try
                {
                    if (saveStore?.Shutdown(TimeSpan.FromSeconds(SaveConfig.SaveWriterShutdownTimeoutSeconds)) == false)
                        Log.Warn("World construction failed: the save writer remains live and its folder stays locked");
                }
                catch (Exception cleanupError)
                {
                    Log.Warn($"World construction failed: could not close its save store: {cleanupError.Message}");
                }
                if (worldBegan) WorldSeed.EndWorld();
            }
            else
                Log.Warn("World construction failed with a worker still running; its store stays open and the seed cannot be changed in this process");
            throw;
        }
    }

    /// <summary>Rebuilds <see cref="Mobs"/> (see <see cref="MobDirector.RefreshMobs"/>).</summary>
    internal void RefreshMobs() => Director.RefreshMobs();

    /// <summary>A block of earth was mined at <paramref name="cell"/>: now and then an earthworm turns up in the hole
    /// (see <see cref="MobDirector.TurnUpWorm"/>).</summary>
    internal void TurnUpWorm(Vector3 cell) => Director.TurnUpWorm(cell);

    /// <summary>Spawns one mob of the named kind with its feet at <paramref name="feet"/>, the scenario
    /// <c>spawn</c> op (see <see cref="MobDirector.SpawnEntity"/>).</summary>
    public bool SpawnEntity(string name, Vector3 feet, int size = SlimeSize.Min, int tier = 0) =>
        Director.SpawnEntity(name, feet, size, tier);

    /// <summary>Kills every living mob <paramref name="selector"/> picks (<c>/killmobs</c>, see
    /// <see cref="MobDirector.KillMobs"/>) and returns how many.</summary>
    public int KillMobs(MobSelector selector) => Director.KillMobs(selector);

    /// <summary>Brings the tamed animals of the player keyed <paramref name="key"/> to <paramref name="feet"/>
    /// (<c>/tamed summon</c>, see <see cref="TamedSummon.Call"/>) and returns how many came.</summary>
    public int SummonTamed(string key, Vector3 feet, out int left)
    {
        left = 0;
        return _wildlife == null ? 0 : new TamedSummon(_wildlife, Persistence, _chunkManager).Call(key, feet, out left);
    }

    /// <summary>Whether the boss <paramref name="entity"/> could be woken from <paramref name="cell"/>
    /// now: the world is playing and that boss's summon rule holds (<see cref="Items.SummonItem"/>). A client judges the
    /// same rule to predict the server's answer.</summary>
    public bool CanSummonBoss(string entity, Vector3 cell) => IsPlaying && Director.CanSummonBoss(entity, cell);

    /// <summary>Wakes the boss <paramref name="entity"/> from <paramref name="cell"/> when
    /// <see cref="CanSummonBoss"/> allows; the summon item's entry point, authoritative worlds only.</summary>
    public bool TrySummonBoss(string entity, Vector3 cell) => IsPlaying && Director.SummonBoss(entity, cell);

    /// <summary>Whether the mob spawners populate the world (<see cref="MobCaps.NaturalSpawns"/>); a profiling test
    /// world turns it off so its scenario's spawns are the only mobs.</summary>
    public bool NaturalMobSpawns
    {
        get => _mobCaps.NaturalSpawns;
        set => _mobCaps.NaturalSpawns = value;
    }

    /// <summary>
    /// The terrain height of the column at (<paramref name="x"/>, <paramref name="z"/>) from the
    /// world's source (<see cref="ChunkManager.WorldSource"/>: worldgen by default): the top solid
    /// cell before player edits, the same lookup the mob spawn ring uses. A source answers every
    /// column, so it is always available.
    /// </summary>
    public bool TryGroundHeight(int x, int z, out int height)
    {
        var column = _chunkManager.WorldSource.GetColumn(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        height = column.Heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
        return true;
    }

    /// <summary>
    /// Grows the tree of the named species rooted in column (<paramref name="x"/>,
    /// <paramref name="z"/>) by up to <paramref name="steps"/> growth pulses, or plants a sapling
    /// on the column's ground when it has no such tree (<see cref="TreeGrowthWriter"/>). Main
    /// thread only; this is the scripted visual tests' <c>grow</c> op's entry point.
    /// <paramref name="yHint"/> centers the column scan (the generated ground + 1). Refused with
    /// <see cref="TreeGrowthStatus.NotGrowable"/> while the world is still loading or for an
    /// unknown species.
    /// </summary>
    public TreeGrowthResult TryGrowTree(string speciesName, int x, int yHint, int z, int steps)
    {
        var species = IsPlaying ? TreeSpeciesRegistry.TryGet(speciesName) : null;
        if (species == null)
            return new TreeGrowthResult(TreeGrowthStatus.NotGrowable, x, yHint, z, 0, 0, 0, 0);

        var result = _treeGrowth.Grow(_chunkManager, species, x, yHint, z, steps, WorldGenerationConfig.Seed,
            _fluidManager, _leafDecay, _falling.OverlapsAny);

        // One synchronous remesh at the root so the grow frame already shows the base; the
        // writer's MarkDirty batch rebuilds every other touched chunk asynchronously. Never loop
        // immediate remeshes here, and never use RemeshAfterBatchEdit: tree blocks are
        // light-neutral, and it would dirty the whole light radius around every touched chunk.
        if (result.MeshCellsWritten > 0)
        {
            var rootCell = new Vector3(result.RootX, result.RootY, result.RootZ);
            _chunkManager.ImmediateRemeshWithBorders(VoxelCoords.ChunkPosOf(rootCell), rootCell);
        }

        // A freshly planted sapling joins the sapling clock and grows on its own over the next
        // few minutes (SaplingManager); an existing tree the call grew needs no clock
        if (result.Status == TreeGrowthStatus.Planted)
            _saplings.Schedule(species.Name, result.RootX, result.RootY, result.RootZ);
        return result;
    }

    /// <summary>
    /// Seconds added to the window clock to get <see cref="LightingTime"/>. Program sets it from
    /// <c>VOXEL_TIME</c> right after construction; a world restored from a save with a lighting
    /// clock overrides it at the Loading -> Playing flip, so the day resumes where it was saved.
    /// </summary>
    public double TimeOffset { get; set; }

    /// <summary>
    /// THE lighting clock: the window (or headless) clock plus <see cref="TimeOffset"/>. Program's
    /// <c>SetLighting</c> and HUD read it, the wind here reads it, and the save stores it as
    /// <see cref="PlayerSaveData.LightingClock"/>.
    /// </summary>
    public double LightingTime => Now + TimeOffset;

    /// <summary>
    /// Moves a server world's headless camera to <paramref name="position"/>. The camera is the
    /// chunk-streaming focus only while no player is connected (see <see cref="Focus"/>); once
    /// players are, chunks stream around each of them instead. No-op for a normal world, whose
    /// camera is driven by input.
    /// </summary>
    public void SetServerFocus(Vector3 position)
    {
        if (!_serverMode)
            return;
        Camera.TestTeleport(position, Camera.Yaw, Camera.Pitch);
    }

    /// <summary>
    /// Publishes this frame's streaming foci: every connected player's position on a server with
    /// players online, the camera otherwise. <see cref="StreamingFocus"/> republishes only when a
    /// focus changed chunk or the set changed, so a still frame allocates nothing.
    /// </summary>
    private void UpdateFocus()
    {
        var players = ServerPlayers;
        if (!_serverMode || players.Count == 0)
        {
            Focus.SetEye(Camera.Position);
            return;
        }

        if (_focusEyes.Length < players.Count)
            _focusEyes = new Vector3[Math.Max(players.Count, _focusEyes.Length * 2)];
        for (var i = 0; i < players.Count; i++)
            _focusEyes[i] = players[i].Position;
        Focus.SetEyes(_focusEyes.AsSpan(0, players.Count));
    }

    /// <summary>Sets the lighting clock so <see cref="LightingTime"/> reads <paramref name="time"/>
    /// (a client following the server's day clock).</summary>
    public void SetLightingTime(double time) => TimeOffset = time - Now;

    /// <summary>Holds the lighting clock still for a paused frame: the window clock keeps running, so
    /// the offset gives that time back. A client follows the server's day clock and is left alone.</summary>
    public void HoldLightingClock(double deltaTime)
    {
        if (_clientMode)
            return;
        TimeOffset -= deltaTime;
    }

    /// <summary>The other players on this client's server, drawn each frame. Empty in singleplayer.</summary>
    public IReadOnlyList<RemotePlayer> RemotePlayers => _remotePlayers;

    /// <summary>Adds a stand-in for another player, drawn as a remote one is (a scenario's passenger, which singleplayer
    /// has no other way to show).</summary>
    internal RemotePlayer AddStandIn(int id, string name)
    {
        var remote = new RemotePlayer(id, name, Player.Rig);
        _remotePlayers.Add(remote);
        return remote;
    }

    /// <summary>The slice trails behind the local and remote players' blade swings; fed outside server mode.</summary>
    internal SliceTrailSystem SliceTrails => _sliceTrails;

    // Feeds the slice trails and the whips' lashes right after the remote players moved, from the same eye, look and back
    // offset the held item is drawn with; cosmetic, so never on a server
    private void UpdateHeldTrails(float deltaTime)
    {
        if (_serverMode)
            return;
        var held = LocalPlayer.HasHeld ? ItemRegistry.TryGet(LocalPlayer.HeldId) : null;
        _sliceTrails.Update(Now, Player, held, Camera.Position, Camera.PlayerYaw, Camera.Pitch,
            HeldItemPose.BackOffset(Camera.ShoulderBlend), _remotePlayers);
        Whips.Update(deltaTime, this, held);
    }

    /// <summary>
    /// Raised on a multiplayer client for every cell its own action just changed locally (id 0 for
    /// a removal), with the id and state the cell now holds: the prediction the intent raised right
    /// after it (<see cref="IntentRaised"/>) will be judged on, so the client can tell the server's
    /// answer to it from an older message (<see cref="ClientPrediction"/>). Null in singleplayer
    /// and on the server.
    /// </summary>
    public Action<int, int, int, ushort, byte>? BlockEdited { get; set; }

    /// <summary>
    /// Raised on a multiplayer client for every action the server has to replay: a mining start or
    /// completion, a placement, a claimed right-click, a throw, a landed attack. The client applied
    /// the action locally as a prediction first (its changed cells were reported through
    /// <see cref="BlockEdited"/> just before); the server answers with what really happened. Null
    /// in singleplayer and on the server.
    /// </summary>
    public Action<WorldIntent>? IntentRaised { get; set; }

    /// <summary>Hands an intent to a connected client's sender; nothing in singleplayer or on a server.</summary>
    internal void RaiseIntent(in WorldIntent intent) => IntentRaised?.Invoke(intent);

    /// <summary>The local player has seen enough of the scene it watches: the authoritative side lets it go, and the others
    /// watch on.</summary>
    internal void SkipScene()
    {
        if (_clientMode) RaiseIntent(WorldIntent.SceneSkip(Camera.Position, Camera.Forward));
        else Stage.Skip(Camera);
    }

    /// <summary>
    /// The chance roll every random item use reads (a firestarter's spark), 0..1. A test seam:
    /// tests make a roll succeed by returning 0.
    /// </summary>
    internal Func<float> UseRoll { get; set; } = static () => Random.Shared.NextSingle();

    /// <summary>
    /// The cell <paramref name="player"/> aims at within <see cref="InteractionReach"/> and the face
    /// the aim entered it through: what a server checks a client's claimed target against, so an
    /// intent can only touch a cell the player's own eye reaches and sees.
    /// </summary>
    public bool RaycastFor(PlayerContext player, bool includeFluids, out Vector3 hit, out Vector3 normal) =>
        player.Raycast(InteractionReach, _chunkManager, out hit, out normal, includeFluids);

    /// <summary>Breaks the block in <paramref name="cell"/> for <paramref name="player"/> with every
    /// consequence a local break has (see <see cref="BlockEditor.BreakBlockFor"/>); public for the
    /// dedicated server. A finished mine also discovers the block for the player (<see cref="Inventory.MarkKnown"/>),
    /// and a server resends the snapshot that carries it. <paramref name="predicted"/> is false for a break the
    /// player's own client did not show (a blade swing's cut), whose sound is then sent to them as well.</summary>
    public bool BreakBlockFor(PlayerContext player, Vector3 cell, bool predicted = true)
    {
        var id = Edits.BlockIdAt(cell);
        if (!Edits.BreakBlockFor(player, cell, predicted)) return false;
        if (player.Inventory.MarkKnown(id)) FlagInventoryChanged(player);
        player.Quests?.OnBroke(id);
        return true;
    }

    /// <summary>
    /// The harvest of <paramref name="player"/>'s finished scythe swing round <paramref name="center"/>
    /// (<see cref="ScytheSweep"/>): every block of the held item's sweep tag within its radius breaks through the full
    /// break path and counts for the player's quests, the chunks they stood in meshed once for the lot. Nothing on a
    /// client (the server reaps and sends the cells) or without a sweeping item in hand. Returns how many it cut;
    /// public for the dedicated server.
    /// </summary>
    public int ReapFor(PlayerContext player, Vector3 center)
    {
        if (_clientMode || player.Inventory.HeldItem is not { Sweep: { } sweep }) return 0;
        var reaped = 0;
        using (_chunkManager.BatchRemesh())
        {
            foreach (var cell in ScytheSweep.Cells(center, sweep.Radius))
            {
                // A ripe crop or cotton plant is picked, not cut: it stays standing, back at its reset stage
                if (Interactions.Harvest.TryHarvestCell(cell))
                {
                    reaped++;
                    continue;
                }
                var id = Edits.BlockIdAt(cell);
                if (!ContentRegistry.IsInTag(sweep.Tag, id) || !Edits.BreakBlockFor(player, cell, predicted: false)) continue;
                player.Quests?.OnBroke(id);
                reaped++;
            }
        }
        return reaped;
    }

    /// <summary>Places <paramref name="player"/>'s selected block against a face it can see (see
    /// <see cref="BlockPlacer.TryPlaceSelectedBlockAt"/>); public for the dedicated server.</summary>
    public bool TryPlaceSelectedBlockAt(PlayerContext player, Vector3 hitCell, Vector3 hitNormal) =>
        TryPlaceSelectedBlockAt(player, hitCell, hitNormal, out _);

    /// <summary>
    /// <see cref="TryPlaceSelectedBlockAt(PlayerContext, Vector3, Vector3)"/> with the right-click's hand order: the main
    /// hand's block, else the offhand's, the one a client's own click placed with.
    /// <paramref name="offhand"/> says which hand placed.
    /// </summary>
    public bool TryPlaceSelectedBlockAt(PlayerContext player, Vector3 hitCell, Vector3 hitNormal, out bool offhand)
    {
        offhand = false;
        if (Placer.TryPlaceSelectedBlockAt(player, hitCell, hitNormal)) return true;
        if (player.Inventory.Offhand.IsEmpty || !player.Inventory.OffhandUsable) return false;
        offhand = true;
        using (player.Inventory.UseHand(offhand: true))
            return Placer.TryPlaceSelectedBlockAt(player, hitCell, hitNormal);
    }

    /// <summary>Whether the last <see cref="TryUseSelected"/> ran in the offhand; public for the dedicated server.</summary>
    public bool LastUseOffhand => RightClick.LastUseOffhand;

    /// <summary>Whether a right-click throw of <paramref name="player"/>'s leaves the offhand (see
    /// <see cref="ThrowAction.OffhandThrows"/>); public for the dedicated server.</summary>
    public static bool ThrowIsOffhand(PlayerContext player) => ThrowAction.OffhandThrows(player.Inventory);

    /// <summary>Lands <paramref name="player"/>'s punch (see <see cref="LeftClickAction.PunchFor"/>); public
    /// for the dedicated server.</summary>
    public bool PunchFor(PlayerContext player) => LeftClick.PunchFor(player);

    /// <summary>Lands one of <paramref name="player"/>'s slice swings (see
    /// <see cref="LeftClickAction.SliceFor"/>); public for the dedicated server.</summary>
    public int SliceFor(PlayerContext player, bool returnSwing) => LeftClick.SliceFor(player, returnSwing);

    /// <summary>Lands one of <paramref name="player"/>'s sword swings (see
    /// <see cref="LeftClickAction.SwordFor"/>); public for the dedicated server.</summary>
    public int SwordFor(PlayerContext player, SwordSwing swing, float charge) => LeftClick.SwordFor(player, swing, charge);

    /// <summary>Lands <paramref name="player"/>'s whip lash, let go at <paramref name="share"/> of its full hold (see
    /// <see cref="WhipAttack.StrikeFor"/>); public for the dedicated server.</summary>
    public bool WhipFor(PlayerContext player, float share) => LeftClick.Whip.StrikeFor(player, player.ViewDirection, share);

    /// <summary>Releases a throw of <paramref name="player"/>'s selected throwable (see
    /// <see cref="ThrowAction.ThrowFor"/>); public for the dedicated server.</summary>
    public bool ThrowFor(PlayerContext player, float charge01) => Throws.ThrowFor(player, charge01);

    /// <summary>Casts <paramref name="player"/>'s held staff's <paramref name="slot"/> through the one cast
    /// seam (see <see cref="SpellCaster.CastFor"/>), paced by <paramref name="pacing"/>; public for the
    /// dedicated server.</summary>
    public CastVerdict CastFor(PlayerContext player, int slot, CastPacing pacing, double now, double slackSeconds,
        float charge = 0f, bool onSelf = false) =>
        Caster.CastFor(player, slot, pacing, now, slackSeconds, charge, onSelf);

    /// <summary>The effect every accepted cast fires (see <see cref="SpellCaster.Effect"/>): by default
    /// <see cref="SpellEffects.Cast"/> in an authoritative world; tests may replace it.</summary>
    public Action<SpellCast>? SpellEffect
    {
        get => Caster.Effect;
        set => Caster.Effect = value;
    }

    /// <summary>Throws <paramref name="inventory"/>'s selected slot onto the ground from an explicit
    /// eye (see <see cref="ThrowAction.ThrowSelected(bool, Vector3, Vector3, Inventory)"/>); public
    /// for the dedicated server.</summary>
    public bool ThrowSelected(bool wholeStack, Vector3 eye, Vector3 forward, Inventory inventory) =>
        Throws.ThrowSelected(wholeStack, eye, forward, inventory);

    /// <summary>Runs <paramref name="player"/>'s right-click (see
    /// <see cref="RightClickAction.TryUseSelected(float, PlayerContext, out RightClickOutcome, bool, bool)"/>);
    /// public for the dedicated server.</summary>
    public bool TryUseSelected(float maxDistance, PlayerContext player, out RightClickOutcome outcome,
        bool allowPlace = true) => RightClick.TryUseSelected(maxDistance, player, out outcome, allowPlace);

    /// <summary>Whether any station block entity (campfire, quern, kiln, cast mold) is tracked,
    /// so a server with none sends no station snapshots.</summary>
    /// <summary>The chests that hold state (a block entity registry; authoritative worlds only, a client keeps
    /// only what the server sends the chest it has open).</summary>
    public ChestManager Chests => _chests;

    /// <summary>The logs standing on tree stumps (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Stumps.StumpManager Stumps { get; } = new();

    /// <summary>The big machines being built (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Building.BuildingSiteManager Sites { get; } = new();

    /// <summary>The tap holes' latex and the taps draining them (authoritative on a server and in singleplayer, a mirror
    /// of the holes on a client).</summary>
    public Simulation.Tapping.TapManager Taps { get; } = new();

    /// <summary>The milkings under way (authoritative on a server and in singleplayer, empty on a client).</summary>
    public Simulation.Milking.MilkingManager Milkings { get; } = new();

    /// <summary>The ingots resting in ingot piles (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Ingots.IngotPileManager IngotPiles { get; } = new();

    /// <summary>The tools lying on the crafting stations (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.WorkStations.StationToolManager StationTools { get; } = new();

    /// <summary>What is written on the signs (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Signs.SignManager Signs { get; } = new();

    /// <summary>The local player's magnifying glass: its search term and the chests that hold a match.</summary>
    internal ChestFilter ChestFilter { get; } = new();

    private readonly Simulation.Ingots.GeneratedIngotPiles _generatedIngots = new();

    /// <summary>The drop manager, for the interactions that hand an item back as a drop when the pool is full.</summary>
    internal DropManager DropSpawner => _dropManager;

    /// <summary>The felled trees still falling, for the save (<see cref="Saves.InFlightSaves"/>).</summary>
    internal IReadOnlyList<TopplingTree> Toppling => _toppling;

    /// <summary>The saplings growing on their own (<see cref="SaplingManager"/>), saved with the stations.</summary>
    internal SaplingManager Saplings => _saplings;

    public Simulation.Lanterns.LanternManager Lanterns { get; } = new();

    /// <summary>The crucibles standing on the ground (authoritative on a server and in singleplayer, a mirror on a client).</summary>
    public Simulation.Crucibles.StandingCrucibleManager StandingCrucibles { get; } = new();

    /// <summary>The lit campfires, for a body that stands in one (<see cref="PlayerBodyProbe.OnLitCampfire"/>).</summary>
    public CampfireManager Campfires => _campfires;

    /// <summary>The kilns and alloy furnaces, for the look-at label's progress bars.</summary>
    public KilnManager Kilns => _kilns;

    /// <summary>The mold cells, for the look-at label's progress bars.</summary>
    public CastingManager Casting => _casting;

    /// <summary>The querns, for the look-at label's progress bar.</summary>
    public QuernManager Querns => _querns;

    /// <summary>The chest panel's UI state: which chest is open and what it shows (see <see cref="ChestView"/>).</summary>
    public ChestView ChestPanel { get; } = new();

    /// <summary>Which chests stand open and what their lids are playing: open while a chest has a viewer (this
    /// player's panel, or a server's players), shut when the last one leaves.</summary>
    public ChestLids ChestLids { get; } = new(ChestModel.Open, ChestModel.Close, ChestModel.Wobble);

    /// <summary>The doors that are swinging open or shut right now: drawn turning and moving the bodies in their
    /// way until the panel arrives. Every side runs its own from the state flips it sees.</summary>
    public DoorSwings DoorSwings { get; }

    /// <summary>The bells that are swinging after a stroke. Every side runs its own from the strokes it sees.</summary>
    public BellSwings BellSwings { get; }

    /// <summary>The waystone registry (names, first discoverers, lost flags); authoritative worlds only.</summary>
    public WaystoneManager Waystones => _waystones;

    /// <summary>
    /// <paramref name="player"/> activates the waystone at <paramref name="cell"/> (see
    /// <see cref="WaystoneManager.DiscoverFor"/>); on a server a waystone new to that player flags its inventory
    /// snapshot for resending. Null on a client, for an unloaded cell or a cell holding no waystone.
    /// </summary>
    public WaystoneDiscovery? DiscoverWaystoneFor(PlayerContext player, Vector3 cell)
    {
        if (_clientMode) return null;
        var found = _waystones.DiscoverFor(_chunkManager, player, (int)cell.X, (int)cell.Y, (int)cell.Z);
        if (found is not { NewToPlayer: true }) return found;
        FlagInventoryChanged(player);
        Sounds.PlayAt(SfxLibrary.WaystoneDiscoverGroup, cell + new Vector3(0.5f, 1f, 0.5f));
        return found;
    }

    /// <summary><paramref name="player"/> renames the waystone at <paramref name="cell"/>, which only its first
    /// discoverer may (see <see cref="WaystoneManager.TryRenameFor"/>); on a server the renamer's snapshot is resent.</summary>
    public bool RenameWaystoneFor(PlayerContext player, Vector3 cell, string? name)
    {
        if (_clientMode || !_waystones.TryRenameFor(player, (int)cell.X, (int)cell.Y, (int)cell.Z, name)) return false;
        FlagInventoryChanged(player);
        return true;
    }

    /// <summary>The cell of the waystone the newest right-click claim named (<see cref="RightClickOutcome.Waystone"/>);
    /// the dedicated server discovers it for the player whose Use it replayed.</summary>
    public Vector3 LastWaystoneCell => RightClick.LastWaystoneCell;

    /// <summary>The local player's waystone trip, held until its destination loads (see <see cref="WaystoneTravel"/>);
    /// on a client, the hold on the spot the server landed it on.</summary>
    internal WaystoneTravel WaystoneTravel { get; }

    /// <summary>
    /// The local player, standing at the waystone at <paramref name="from"/>, travels to the one at <paramref name="to"/>
    /// (<see cref="WaystoneTeleport"/>: discovered, not lost, mana strictly over half unless creative or flying, which the
    /// trip drains). On <see cref="WaystoneTeleportVerdict.Teleport"/> the trip starts (<see cref="WaystoneTravel"/>); a
    /// refusal changes nothing. Singleplayer only: a client or a server refuses (<see cref="WaystoneTeleportVerdict.NotAtWaystone"/>),
    /// a server's players travel through their own intent.
    /// </summary>
    public WaystoneTeleportVerdict TeleportViaWaystone(Vector3 from, Vector3 to)
    {
        var fromCell = ((int)from.X, (int)from.Y, (int)from.Z);
        var toCell = ((int)to.X, (int)to.Y, (int)to.Z);
        if (_clientMode || _serverMode || !IsPlaying
            || !WaystoneTeleport.IsAtWaystone(_chunkManager, Camera.Position, fromCell, InteractionReach))
            return WaystoneTeleportVerdict.NotAtWaystone;
        var verdict = WaystoneTeleport.TryPay(Inventory.Waystones, _waystones.Peek(toCell.Item1, toCell.Item2, toCell.Item3),
            fromCell, toCell, WaystoneTeleport.IsFree(Camera.IsCreative, Camera.IsFlying), _health.Mana);
        if (verdict != WaystoneTeleportVerdict.Teleport) return verdict;
        Sounds.Play(SfxLibrary.WaystoneTravelGroup);
        WaystoneTravel.Begin(toCell);
        return verdict;
    }

    /// <summary>The quest log a blow from <paramref name="striker"/> credits: the local player's in singleplayer,
    /// the connected player's whose pool it is on a server, none on a client (its mobs are mirrors).</summary>
    internal QuestLog? QuestsOf(PlayerHealth? striker)
    {
        if (striker == null || _clientMode) return null;
        if (!_serverMode) return striker == _health ? LocalPlayer.Quests : null;
        foreach (var connected in ServerPlayers)
            if (connected.Status == striker) return connected.Quests;
        return null;
    }

    /// <summary>The quest log of the player who owns <paramref name="inventory"/>, null once they left.</summary>
    internal QuestLog? QuestsOf(Inventory inventory)
    {
        if (!_serverMode) return ReferenceEquals(inventory, Inventory) ? LocalPlayer.Quests : null;
        foreach (var connected in ServerPlayers)
            if (ReferenceEquals(connected.Inventory, inventory)) return connected.Quests;
        return null;
    }

    // A server resends a player's inventory snapshot once its discovered list changed
    internal void FlagInventoryChanged(PlayerContext player)
    {
        if (!_serverMode) return;
        foreach (var connected in ServerPlayers)
            if (connected.Context == player)
                connected.InventoryChanged = true;
    }

    /// <summary>Toasts <paramref name="text"/> to the player who owns <paramref name="inventory"/>: the local one, or a
    /// connected one through the toasts its server sends (<see cref="ServerPlayer.Toasts"/>).</summary>
    internal void ToastFor(Inventory inventory, string text)
    {
        foreach (var connected in ServerPlayers)
            if (ReferenceEquals(connected.Inventory, inventory))
            {
                connected.Toasts.Enqueue(text);
                return;
            }
        Toast.Show(text);
    }

    /// <summary>The bloomeries and anvils (iron works); authoritative worlds tick them, a client's are mirrors.</summary>
    public SmithingStations Smithing => _smithing;

    /// <summary>Whether this world is a multiplayer client's mirror (the server decides outcomes).</summary>
    internal bool IsClientMode => _clientMode;

    /// <summary>Whether this world is a dedicated server's (no local player of its own).</summary>
    internal bool IsServerMode => _serverMode;

    /// <summary>The world's random tick (grass, mud, vines), for a test to force a cell's tick.</summary>
    internal RandomTickManager RandomTicks => _randomTicks;

    /// <summary>A body whose feet are at <paramref name="feet"/> (footprint <paramref name="halfWidth"/> to each side)
    /// landed after a fall of <paramref name="fallBlocks"/>: when it came down on a bellows
    /// (<see cref="BellowsProbe"/>), the lit bloomeries and carburizing smelteries with a tuyere against it heat up. The local player's landings
    /// come from <see cref="LocalPlayer"/>, the mobs' from <see cref="Update"/> and a server's players' from their
    /// accepted states. A client never presses.</summary>
    public bool PressBellows(Vector3 feet, float halfWidth, float fallBlocks) =>
        !_clientMode && BellowsProbe.TryFind(_chunkManager, feet, halfWidth, out var cell) && PumpBellowsAt(cell, fallBlocks);

    // A press on the bellows at the cell, by a landing body or a mechanical bellows' stroke: every lit bloomery and
    // carburizing smeltery with a tuyere against it heats up
    private bool PumpBellowsAt((int X, int Y, int Z) cell, float fallBlocks)
    {
        Sounds.PlayAt(SfxLibrary.BellowsGroup, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f));
        return _smithing.Bloomeries.PressBellows(cell, fallBlocks) | _kilns.PressBellows(cell, fallBlocks);
    }

    /// <summary>One tool hit on the work station at <paramref name="cell"/> (singleplayer's stroke, or the server
    /// replaying a <see cref="NetIntentKind.Hammer"/> intent): the hit counts when there is a recipe to work on it and
    /// its gap has run down to within <paramref name="slackSeconds"/>; the tool's own pace is
    /// <paramref name="gapSeconds"/>. A finished work drops its result and byproduct on top of the station and counts
    /// as a craft for the striker's <paramref name="quests"/>.</summary>
    public WorkHit WorkStationHitFor(Vector3 cell, float gapSeconds, float slackSeconds, QuestLog? quests = null) =>
        Interactions.WorkStationHit(cell, gapSeconds, slackSeconds, quests);

    /// <summary>One left-click blow on the tree stump at <paramref name="cell"/> (a <see cref="NetIntentKind.StumpHit"/> intent):
    /// splits the log standing on it when <paramref name="split"/> (an axe's blow), wobbles it otherwise. False when the
    /// stump holds none.</summary>
    public bool StumpHitFor(Vector3 cell, bool split) =>
        RightClick.Stump.TryHit((int)cell.X, (int)cell.Y, (int)cell.Z, split);

    /// <summary>The battle towers' floor locks (piles and doors); authoritative worlds tick them, a client's are
    /// display-only mirrors.</summary>
    public TowerManager Towers => _towers;

    /// <summary>A player opened the chest at <paramref name="cell"/> (singleplayer's chest input, the server's chest
    /// session): a tower's piles round it rise and its altar's ritual may begin, and a dungeon's sleepers wake.</summary>
    internal void OnChestOpened((int X, int Y, int Z) cell)
    {
        _towers.AlarmPilesNear(cell);
        _towers.BeginRitualFromChest(cell);
        Director.AlarmSleepersAt(cell);
    }

    /// <summary>Clears floor <paramref name="floor"/> of the tower around <paramref name="near"/> at once (the
    /// scenario op): its piles deplete and its tagged skeletons die. Never on a client.</summary>
    public bool ClearTowerFloor(Vector3 near, int floor) => !_clientMode && _towers.ClearFloor(near, floor, Skeletons);

    /// <summary>Marks the Skeleton King of the tower around <paramref name="near"/> killed (the <c>towerdefeat</c>
    /// scenario op), so the tower collapses like after a real kill. Never on a client.</summary>
    public bool DefeatTower(Vector3 near) => !_clientMode && _towers.DefeatAt(near);

    /// <summary>
    /// A click on the tower altar at <paramref name="cell"/>: the authoritative world (singleplayer, or a server
    /// replaying a client's Use intent) begins the ritual when every floor is open (<see cref="TowerManager.BeginRitual"/>,
    /// idempotent); a client only judges it from its mirror (<see cref="TowerManager.JudgeAltar"/>), a prediction for its
    /// toast. <see cref="AltarVerdict.NoTower"/> while the world is not playing.
    /// </summary>
    public AltarVerdict UseAltar(Vector3 cell)
    {
        if (!IsPlaying) return AltarVerdict.NoTower;
        int x = MathUtils.FloorToInt(cell.X), y = MathUtils.FloorToInt(cell.Y), z = MathUtils.FloorToInt(cell.Z);
        return _clientMode ? _towers.JudgeAltar(x, y, z) : _towers.BeginRitual(x, y, z);
    }

    /// <summary>The cell of the altar the newest right-click claim named (<see cref="RightClickOutcome.Altar"/>).</summary>
    public Vector3 LastAltarCell => RightClick.LastAltarCell;

    /// <summary>Writes the server-owned stations. A placed lantern is not one: its cell's block says whether it burns.</summary>
    public void WriteStations(PacketWriter writer) => StationNetCodec.WriteWorld(writer,
        _campfires, _querns, _kilns, _casting, _smithing, _towers, ChestLids, Stumps, StandingCrucibles, IngotPiles,
        Power, Machines, Pipes.Ports, FluidPipes.Ports, Works, Pyramids, Gardens, Shrines, CharcoalPiles, Taps, StationTools,
        Electricity.Networks, Sites);

    /// <summary>The lit log piles smoldering into charcoal.</summary>
    public Simulation.Charcoal.CharcoalPileManager CharcoalPiles { get; } = new();

    /// <summary>The blocks on fire: ask <c>Fires.IsBurning(x, y, z)</c> whether a block burns.</summary>
    public Simulation.Fire.BlockFireManager Fires { get; } = new();

    private Simulation.Fire.WorldFireHost? _fireHost;

    /// <summary>What a block fire does to this world (the burn-away break path, a lit fuse); the authoritative side's.</summary>
    internal Simulation.Fire.IFireHost FireHost => _fireHost ??= new Simulation.Fire.WorldFireHost(this, _chunkManager, _dropManager);

    /// <summary>The alembics, orb tables and gas pipes of the arcana.</summary>
    public ArcanaWorks Works { get; } = new();

    /// <summary>How near steam the alembic whose cauldron is at <paramref name="lower"/> is.</summary>
    internal SteamReach SteamAtAlembic((int X, int Y, int Z) lower) => SteamSupply.AtAlembic(_chunkManager, _kilns, lower,
        at => FluidPipes.SuppliesWater(_chunkManager, at), Works.Steam);

    /// <summary>The power networks (plans/TODO.md P-19): hand cranks, water wheels and their shafts.</summary>
    public PowerManager Power { get; }

    /// <summary>The powered machines (plans/TODO.md P-21): stamp mills, sawmills and mechanical bellows.</summary>
    /// <summary>The integrity sweep of the machine structures (a stamp mill): a blasted one reverts to its source block.</summary>
    public MachineStructures MachineStructureSweep { get; } = new();

    /// <summary>The museum pedestals and the skeletons on them; a client reads its server's from the cells.</summary>
    public MuseumPedestals Pedestals { get; }

    /// <summary>The edits of the big wheels: placed whole, taken down whole, and an old one made whole.</summary>
    internal WheelEdits Wheels { get; }

    public MachineManager Machines { get; }

    /// <summary>The item pipes (plans/TODO.md P-20) that carry items between chests and machines.</summary>
    public PipeManager Pipes { get; }

    /// <summary>Where a station that throws its product out as it finishes sends it: its pipes first, then the ground.</summary>
    public StationOutput StationOutput { get; }

    /// <summary>The fluid pipes (plans/TODO.md P-20) that carry fluid sources to outlets and barrels.</summary>
    public FluidPipeManager FluidPipes { get; }

    /// <summary>
    /// One multiplayer-client frame: no local simulation, only the camera (and only once the chunk
    /// under it has streamed in, so it cannot fall through a world that has not arrived), the mesh
    /// pass, remote player interpolation and the selection raycast. Mobs, drops, fluids,
    /// explosions and edits are the server's.
    /// </summary>
    private void UpdateClient(double deltaTime, IKeyboard? keyboard)
    {
        Persistence.UpdateClientMapCache(deltaTime);
        Fires.UpdateMirror((float)deltaTime);
        UpdateFocus();
        _chunkManager.Update(Focus.Chunks);
        UpdateLod(deltaTime);
        LocalPlayer.ApplyGear(simulatesMana: false);
        LocalPlayer.UpdateCraftingStations((float)deltaTime);
        // A waystone trip the server landed stays put until this side's chunks there are in
        WaystoneTravel.Update(deltaTime);
        TempWebs.Update((float)deltaTime, null);

        Rides.UpdateLocal((float)deltaTime, _health.IsDead);
        // The carts step before the camera, so a rider's eye sits on its cart as this frame draws it
        Railway.Update((float)deltaTime);
        Railway.Riding.UpdateLocal(_health.IsDead);
        var feet = Camera.Position - new Vector3(0f, Camera.EyeHeight, 0f);
        if (_chunkManager.ChunkAt(MathUtils.FloorToInt(feet.X), MathUtils.FloorToInt(feet.Y),
                MathUtils.FloorToInt(feet.Z)) != null)
            Camera.Update((float)deltaTime, keyboard, _chunkManager, _mobs);

        Placer.AdvancePlacePop(deltaTime);
        _chunkManager.Wear.Update((float)deltaTime, PlayerConfig.BlockWearSeconds, _chunkManager);
        // A client's networks turn at the server's speeds (the station snapshot), from its own mirrored cells
        Power.Update((float)deltaTime, _chunkManager, authoritative: false);
        Machines.UpdateMirror((float)deltaTime, _chunkManager, Power);
        Electricity.Update((float)deltaTime);
        LocalPlayer.UpdatePlayerModel(deltaTime, _chunkManager);

        // Each other rider sits on its mount as this client shows it
        Rides.PinRemoteRiders(_remotePlayers);
        Railway.Riding.PinRemoteRiders(_remotePlayers);
        foreach (var remotePlayer in _remotePlayers)
            remotePlayer.Update(deltaTime, _chunkManager);
        UpdateHeldTrails((float)deltaTime);

        // The purely cosmetic systems a client's own edits still feed (mining debris, leaf bursts
        // and the ambient leaf fall) run locally, or what WorldRenderer.Render draws would hang in
        // mid-air. Falling blocks and primed blocks are never created on a client (see BlockEditor.RemoveBlock),
        // so their ticks stay the server's: the falling cubes and primed blocks drawn here are the
        // server's, mirrored from its EntityList
        // (ClientMirror.ApplyNetworkMirrors), and only the fuses burn down locally so the flash
        // keeps its pace between snapshots. The station mirrors only animate (a quern top turning
        // between snapshots) and feed the fire particles; the server runs the stations and its
        // StationState snapshots replace them. A throw this client released flies as a cosmetic
        // copy of the server's, which alone deals damage and lands as a drop.
        FrameProfiler.Begin(ProfileSection.Entities);
        _leaves.Update((float)deltaTime, Camera.RenderEye, _chunkManager, windTime: LightingTime);
        _debris.Update((float)deltaTime, _chunkManager);
        Crumbles.Update((float)deltaTime);
        _campfires.Animate((float)deltaTime);
        _querns.Animate((float)deltaTime);
        // A mirrored pour fills on between station snapshots
        _casting.AnimateMirrors((float)deltaTime);
        Stumps.Animate((float)deltaTime);
        Statues.Animate((float)deltaTime);
        Pedestals.Update((float)deltaTime, null);
        Taps.Animate((float)deltaTime, _chunkManager);
        _tapDrips.Update((float)deltaTime, this);
        _fallSpray?.Update((float)deltaTime, Camera.RenderEye);
        MilkStream.Update((float)deltaTime, this);
        ChestLids.Update((float)deltaTime, ChestPanel.OpenCell);
        // A client holds no chest contents: its server sends the matches
        ChestFilter.Update((float)deltaTime, Inventory, chests: null, _chunkManager, Camera.Position);
        // A client owns its own body, so its doors move it; the mobs and drops are the server's to move
        DoorSwings.Update((float)deltaTime);
        DoorPush.PushPlayer(DoorSwings.Active, Camera, _chunkManager);
        DoorSwings.Release(Director.RefreshTargets(), Mobs);
        BellSwings.Update((float)deltaTime);
        _slimes?.AnimateMirrors((float)deltaTime, _debris);
        _goblins?.AnimateMirrors((float)deltaTime, _debris, _chunkManager, DayCycle.NightFactor(LightingTime));
        _hellMobs?.AnimateMirrors((float)deltaTime, _debris);
        _skyMobs?.AnimateMirrors((float)deltaTime, _debris);
        _wildlife?.AnimateMirrors((float)deltaTime, _debris);
        _caveMobs?.AnimateMirrors((float)deltaTime, _debris);
        GardenMobs.AnimateMirrors((float)deltaTime, _debris);
        _skeletons?.AnimateMirrors((float)deltaTime, _debris);
        _kings?.AnimateMirrors((float)deltaTime, _debris);
        _gardenBosses?.AnimateMirrors((float)deltaTime, _debris);
        ForestEntManager?.AnimateMirrors((float)deltaTime, _debris);
        _sandworms?.AnimateMirrors((float)deltaTime, _chunkManager);
        Dummies.AnimateMirrors((float)deltaTime);
        // The server's primed blocks, lit sticks and falling cubes glide on between its snapshots, and a falling cube shoves this
        // client's own body aside as in singleplayer
        Explosions.AnimateMirrors((float)deltaTime, _chunkManager);
        ExplosiveEffects.UpdateFuses((float)deltaTime, Explosions);
        _falling.AnimateMirrors((float)deltaTime, _chunkManager);
        foreach (var block in _falling.Falling)
            Camera.PushOutOf(block.Position, FallingBlock.HalfExtent, _chunkManager);
        ForestEntManager?.KeepOut(Camera, _chunkManager);
        // A tree the server felled falls here as a cosmetic copy (BlockEditor.MirrorFell): no drops, no strikes
        Edits.UpdateToppling((float)deltaTime);
        Ambient.UpdateSprites((float)deltaTime);
        Ambient.UpdateStatusParticles((float)deltaTime);
        Ambient.UpdateBloomClouds((float)deltaTime);
        Ambient.UpdateCaveMotes((float)deltaTime, EyeCaveBiome);
        Ambient.UpdateSurfaceMotes((float)deltaTime, EyeSurfaceBiome, EyeCaveBiome,
            CritterHoursRule.Admits(CritterHours.Day, DayCycle.NightFactor(LightingTime)));
        Ambient.UpdateBossEffects((float)deltaTime);
        WormEffects?.Update((float)deltaTime, Sandworms);
        CollapseEffects?.Update((float)deltaTime);
        StatueCrumbles?.Update((float)deltaTime);
        ConqueredEffects?.Update((float)deltaTime);
        ChamberSeals?.Update((float)deltaTime);
        _towers.AnimateMirrors((float)deltaTime);
        DomeEffects?.Update((float)deltaTime);
        Puzzles.UpdateMirror((float)deltaTime, Camera.Position);
        _puzzleEffects?.Update((float)deltaTime);
        GardenEffects?.Update((float)deltaTime);
        DungeonHud?.Update((float)deltaTime);
        ChannelEffects?.Update((float)deltaTime);
        Camera.Scene.Update((float)deltaTime);
        Ambient.GatherStationFires((float)deltaTime);
        Ambient.AddGoblinTorches();
        _fire.Update((float)deltaTime, Ambient.FireCells, Camera.RenderEye, wind: Wind.Direction(LightingTime));
        Ambient.UpdateTorchFlames((float)deltaTime, Wind.Direction(LightingTime));
        Ambient.UpdateBubbles((float)deltaTime);
        Footprints.Update((float)deltaTime, _chunkManager);
        Throws.UpdateThrown((float)deltaTime);
        // The server's projectiles fly on between its snapshots
        ClientMirror.AdvanceProjectiles((float)deltaTime);
        ClientMirror.Lures.Advance((float)deltaTime);
        ClientMirror.AnimateMirrors((float)deltaTime);
        Throws.RefreshProjectiles();
        Ambient.UpdateSplashes((float)deltaTime);
        Ambient.UpdateProjectileTrails((float)deltaTime);
        // The server's spell bodies fly on between its snapshots
        Circles.Board.Advance((float)deltaTime);
        Swarms.Board.Advance((float)deltaTime);
        RightClick.Charge.Update();
        Feedback?.Update((float)deltaTime);
        _voices?.Tick((float)deltaTime);
        FrameProfiler.End(ProfileSection.Entities);

        UpdateHud((float)deltaTime);
        // The pool itself is the server's (ClientMirror.ApplyNetworkHealth mirrors it); only the
        // damage flash fades here
        _health.Update((float)deltaTime);

        FrameProfiler.Begin(ProfileSection.Raycast);
        LeftClick.UpdateSelection();
        FrameProfiler.End(ProfileSection.Raycast);
    }

    /// <summary>Scenario seam: the nearest galeraptor not in an attack starts <paramref name="attack"/> on the player now,
    /// whatever its cooldowns say; false with none free (or none that can, a boulder with no ground near).</summary>
    internal bool BeginRaptorAttack(RaptorAttack attack) =>
        _skyMobs?.BeginRaptorAttack(attack, Camera, _chunkManager) == true;

    /// <summary>Scenario seam: damages every live mob (see <see cref="MobDirector.DamageAllMobs"/>).</summary>
    internal void DamageAllMobs(int amount) => Director.DamageAllMobs(amount);

    /// <summary>Scenario seam: makes the live mob nearest <paramref name="near"/> a champion (see
    /// <see cref="MobDirector.MakeChampionNear"/>).</summary>
    internal bool MakeChampionNear(Vector3 near, ChampionTrait trait) => Director.MakeChampionNear(near, trait);

    /// <summary>Scenario seam: applies a status effect to the local player's own pool, refused while
    /// the camera is immune (creative, flying) or the player is dead (see
    /// <see cref="StatusEffects.Apply(PlayerHealth, bool, string, float)"/>).</summary>
    internal bool ApplyPlayerEffect(string effectName, float durationScale) =>
        StatusEffects.Apply(_health, Camera.IsImmune, effectName, durationScale);

    /// <summary>
    /// One gameplay frame. Each block of work runs under its own profiler section; the autosave
    /// runs under <see cref="ProfileSection.Save"/>, which never nests inside another section.
    /// While <see cref="WorldPhase.Loading"/> only the streaming runs (<see cref="UpdateLoading"/>),
    /// and once <see cref="WorldPhase.Disposed"/> it does nothing.
    /// </summary>
    public void Update(double deltaTime, IKeyboard? keyboard)
    {
        if (_window == null)
            _headlessTime += deltaTime;
        if (Phase == WorldPhase.Disposed)
            return;
        if (_clientMode)
        {
            UpdateClient(deltaTime, keyboard);
            return;
        }
        if (Phase == WorldPhase.Loading)
        {
            UpdateLoading(deltaTime);
            return;
        }

        FrameProfiler.Begin(ProfileSection.Player);
        LocalPlayer.UpdateArrival(_chunkManager, deltaTime);
        LocalPlayer.UpdateCraftingStations((float)deltaTime);
        // A waystone traveler stays over its destination until it has loaded
        WaystoneTravel.Update(deltaTime);
        FrameProfiler.End(ProfileSection.Player);

        FrameProfiler.Begin(ProfileSection.Camera);
        if (_serverMode) Rides.UpdateServer();
        else Rides.UpdateLocal((float)deltaTime, _health.IsDead);
        // The carts step before the camera, so a rider's eye sits on its cart as this frame draws it
        Railway.Update((float)deltaTime);
        if (!_serverMode) Railway.Riding.UpdateLocal(_health.IsDead);
        Camera.Update((float)deltaTime, keyboard, _chunkManager, _mobs);
        FrameProfiler.End(ProfileSection.Camera);

        FrameProfiler.Begin(ProfileSection.Player);

        // A server's hovering camera is nobody: its pool never changes, and each connected
        // player's status is ticked by the server (ServerPlayer.TickStatus)
        if (!_serverMode)
            LocalPlayer.UpdateHealth((float)deltaTime, _chunkManager);
        Placer.AdvancePlacePop(deltaTime);
        _chunkManager.Wear.Update((float)deltaTime,
            PlayerConfig.BlockWearSeconds + (_serverMode ? NetworkConfig.NetBlockWearGraceSeconds : 0f), _chunkManager);
        LocalPlayer.UpdatePlayerModel(deltaTime, _chunkManager);

        // The chunk update below times itself, so the player span closes here.
        FrameProfiler.End(ProfileSection.Player);

        // After the camera moved this frame, as the chunk update always read it; the chunk update
        // times itself, as ChunkUnload / ChunkApply / ChunkDirty
        UpdateFocus();
        _chunkManager.Update(Focus.Chunks);

        UpdateLod(deltaTime);

        FrameProfiler.Begin(ProfileSection.Entities);

        // Saved mobs and drops whose chunk has streamed in since the flip; RefreshMobs below
        // picks the new mobs up this same frame. Returns at once, once nothing is pending.
        Persistence.RestorePendingEntities(deltaTime);

        Pickup.Update(deltaTime);

        Explosions.Update((float)deltaTime, _chunkManager, _dropManager, _fluidManager, _falling, _leaves, _leafDecay);
        CharcoalPiles.Update((float)deltaTime, _chunkManager, _dropManager, _fluidManager, _leafDecay, _falling);
        // The fire's own tick of the burning blocks: each burns through, spreads or is rained out
        Fires.Update((float)deltaTime, _chunkManager, FireHost, WeatheringInputs.Of(this), Random.Shared);
        // Every blast this frame hurts and shoves the players and mobs in range, and is shown (a server sends it on)
        foreach (var blast in Explosions.Blasts)
        {
            ExplosiveEffects.Show(blast);
            _blastHarm.Strike(blast);
            MakeNoise(blast.Center, TRexConfig.BlastNoiseBlocks * MathF.Max(1f, blast.Size));
        }
        ExplosiveEffects.UpdateFuses((float)deltaTime, Explosions);
        _falling.Update((float)deltaTime, _chunkManager, _dropManager, _fluidManager);
        // A cube that settled thuds like the block set down, and throws a skirt of its own chips (cosmetic, so never
        // on a server)
        foreach (var landing in _falling.Landings)
        {
            if (BlockType.PlaceSfxOf(landing.BlockId) is { } thud) Sounds.PlayAt(thud, landing.Cell + new Vector3(0.5f));
            if (!_serverMode)
                GroundDust.LandBlock(landing.Cell, landing.BlockId, landing.FallBlocks, landing.Submerged, _debris,
                    _chunkManager.ColumnSource);
        }
        _leaves.Update((float)deltaTime, Camera.RenderEye, _chunkManager, windTime: LightingTime);
        _debris.Update((float)deltaTime, _chunkManager);
        Crumbles.Update((float)deltaTime);
        _campfires.Update((float)deltaTime, _chunkManager, _dropManager);
        Power.Update((float)deltaTime, _chunkManager, authoritative: true);
        Electricity.Update((float)deltaTime);
        MachineStructureSweep.Update((float)deltaTime, _chunkManager);
        Pedestals.Update((float)deltaTime, _dropManager);
        Wheels.Update((float)deltaTime);
        _querns.Update((float)deltaTime, _chunkManager, _dropManager, Power);
        Machines.Update((float)deltaTime, _chunkManager, Power, _dropManager, _chests, Pipes, PumpBellowsAt);
        Pipes.Update((float)deltaTime, _chunkManager, _chests, Machines, _dropManager);
        FluidPipes.Update((float)deltaTime, _chunkManager, _smithing.Barrels, ((IItemUseWorld)ItemUse).ScoopFluidCell,
            ((IItemUseWorld)ItemUse).PourFluidCell);
        Works.Update((float)deltaTime, _chunkManager, SteamAtAlembic, Interactions.Arcana.Outlet);
        Stumps.Update((float)deltaTime, _chunkManager, _dropManager);
        Sites.Update(_chunkManager, _dropManager);
        IngotPiles.Update(_chunkManager, _dropManager);
        Signs.Update(_chunkManager);
        StationTools.Update(_chunkManager);
        _generatedIngots.Update((float)deltaTime, _chunkManager, IngotPiles, Director.RefreshTargets());
        StandingCrucibles.Update(_chunkManager, _dropManager);
        _chests.Update(_chunkManager, _dropManager);
        Lanterns.Update((float)deltaTime, _chunkManager, _dropManager);
        Lanterns.UpdateHeld((float)deltaTime, this, _serverMode);
        ChestLids.Update((float)deltaTime, ChestPanel.OpenCell);
        ChestFilter.Update((float)deltaTime, Inventory, _chests, _chunkManager, Camera.Position);
        // A door moves whoever stands where it comes to rest: the mobs and drops here, and the local body (a server's
        // players move their own, each on its client)
        DoorSwings.Update((float)deltaTime);
        DoorPush.PushBodies(DoorSwings.Active, Mobs, _dropManager.Drops, _chunkManager);
        if (!_serverMode)
            DoorPush.PushPlayer(DoorSwings.Active, Camera, _chunkManager);
        DoorSwings.Release(Director.RefreshTargets(), Mobs);
        BellSwings.Update((float)deltaTime);
        _waystones.Update(_chunkManager);
        Searches.Poll();
        _kilns.Update((float)deltaTime, _chunkManager, _dropManager);
        _smithing.Update((float)deltaTime, _chunkManager, _dropManager, WeatherNow);
        // A mob landing on a bellows works it like a player does (see PressBellows), and one that fell far is heard
        foreach (var mob in _mobs)
        {
            if (!mob.TryTakeDryLanding(out var fall)) continue;
            var mobFeet = mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f);
            PressBellows(mobFeet, mob.BodyHalfExtent, fall);
            if (mob.LandsAudibly) LandingSfx.Sound(Sounds, _chunkManager, _mobs, mobFeet, mob.BodyHalfExtent, fall);
        }
        // A pour bound to a connected player (its PlayerContext) drains that player's crucible; the
        // local player's context stands for the rest
        _casting.Update((float)deltaTime, _chunkManager, _dropManager, LocalPlayer.LocalContext(), InteractionReach, _kilns);
        Taps.Update((float)deltaTime, _chunkManager, LocalPlayer.LocalContext(), InteractionReach);
        Milkings.Update((float)deltaTime, _mobs, _chunkManager, LocalPlayer.LocalContext());
        if (!_serverMode) _tapDrips.Update((float)deltaTime, this);
        _fallSpray?.Update((float)deltaTime, Camera.RenderEye);
        if (!_serverMode) MilkStream.Update((float)deltaTime, this);
        Ambient.GatherStationFires((float)deltaTime);
        Ambient.AddGoblinTorches();
        // The lighting clock (window time plus VOXEL_TIME), so the smoke blows the way the leaves lean
        var wind = Wind.Direction(LightingTime);
        _fire.Update((float)deltaTime, Ambient.FireCells, Camera.RenderEye, wind: wind);
        Ambient.GatherLavaVents(Camera.RenderEye);
        _lavaFire.Update((float)deltaTime, Ambient.LavaVents, Camera.RenderEye, wind: wind);
        // Hot springs steam while the eye is in range; cosmetic, so never on a server
        if (!_serverMode)
            Ambient.UpdateSpringSteam((float)deltaTime, Camera.RenderEye);
        Ambient.UpdateTorchFlames((float)deltaTime, wind);
        Ambient.UpdateBubbles((float)deltaTime);
        Footprints.Update((float)deltaTime, _chunkManager);

        // Falling cubes shove the player aside instead of landing inside them; strictly
        // one-way, the player never deflects a cube
        foreach (var block in _falling.Falling)
            Camera.PushOutOf(block.Position, FallingBlock.HalfExtent, _chunkManager);
        if (!_serverMode) ForestEntManager?.KeepOut(Camera, _chunkManager);

        // The mobs: their targets, the slime and goblin updates and the damage they deal (MobDirector)
        Director.Update(deltaTime);
        TempWebs.Update((float)deltaTime, _mobs);
        // After the fish moved; the local angler's eye is refreshed for the line's reach (a server's players carry theirs)
        if (!_serverMode) LocalPlayer.LocalContext();
        Fishing.Update((float)deltaTime, _chunkManager, Wildlife, _dropManager);
        _voices?.Tick((float)deltaTime);

        // After every mob manager and before the thrown items, so a mob killed or despawned
        // this frame is never hit by a projectile or drawn a healthbar.
        Director.RefreshMobs();
        MobSeparation.Separate(_mobs, _chunkManager);
        // A walking mob's footfall sounds on the block under it (a server queues it for the players near)
        Footsteps.TakeMobFootfalls(_mobs, _chunkManager, Sounds, _serverMode ? null : Camera.Position);
        // A mob that landed this frame kicks up its dust and an affected mob sheds its effects'
        // particles; a server spawns no particles
        if (!_serverMode)
        {
            _dust.TakeMobLandings(_mobs, _chunkManager, _debris);
            Ambient.UpdateSprites((float)deltaTime);
            Ambient.UpdateStatusParticles((float)deltaTime);
            Ambient.UpdateBloomClouds((float)deltaTime);
            Ambient.UpdateCaveMotes((float)deltaTime, EyeCaveBiome);
            Ambient.UpdateSurfaceMotes((float)deltaTime, EyeSurfaceBiome, EyeCaveBiome,
                CritterHoursRule.Admits(CritterHours.Day, DayCycle.NightFactor(LightingTime)));
            Ambient.UpdateBossEffects((float)deltaTime);
            WormEffects?.Update((float)deltaTime, Sandworms);
            CollapseEffects?.Update((float)deltaTime);
            StatueCrumbles?.Update((float)deltaTime);
            ConqueredEffects?.Update((float)deltaTime);
            ChamberSeals?.Update((float)deltaTime);
            DomeEffects?.Update((float)deltaTime);
            _puzzleEffects?.Update((float)deltaTime);
            GardenEffects?.Update((float)deltaTime);
            DungeonHud?.Update((float)deltaTime);
            ChannelEffects?.Update((float)deltaTime);
            Camera.Scene.Update((float)deltaTime);
        }

        Edits.UpdateToppling((float)deltaTime);
        Throws.UpdateThrown((float)deltaTime);
        // The hit's fragments fly and bill what they touch before the draw list is rebuilt below
        Shrapnel.Update((float)deltaTime);
        Swarms.Update((float)deltaTime);
        Throws.RefreshProjectiles();
        Shrapnel.AppendTo(_projectiles);
        Spells?.Update((float)deltaTime);
        Circles.Update((float)deltaTime);
        if (!_serverMode) RightClick.Charge.Update();
        Ambient.UpdateSplashes((float)deltaTime);
        Ambient.UpdateProjectileTrails((float)deltaTime);
        Feedback?.Update((float)deltaTime);
        // Remote player poses ease toward the last broadcast and drive their own walk cycles; a rider sits on its seat
        Rides.PinRemoteRiders(_remotePlayers);
        Railway.Riding.PinRemoteRiders(_remotePlayers);
        for (var i = 0; i < _remotePlayers.Count; i++)
            _remotePlayers[i].Update(deltaTime, _chunkManager);
        UpdateHeldTrails((float)deltaTime);
        FrameProfiler.End(ProfileSection.Entities);

        // Chunks that streamed in this frame hand over their water/air frontier, so a sea a
        // cave broke into starts flowing as soon as it is loaded rather than waiting for the
        // player to disturb something next to it
        FrameProfiler.Begin(ProfileSection.FluidWake);
        _fluidManager.WakeLoadedChunks(_chunkManager);
        FrameProfiler.End(ProfileSection.FluidWake);

        FrameProfiler.Begin(ProfileSection.FluidTick);

        // Runs after every path that can edit a block this frame, so the cells they scheduled
        // are all in the same tick
        _fluidManager.Update((float)deltaTime, _chunkManager, _dropManager);
        // Lava that hardened this frame gives off steam; cosmetic, so never on a server
        if (!_serverMode)
            Ambient.PuffSteam(_fluidManager.HardenedCells);

        FrameProfiler.End(ProfileSection.FluidTick);

        // Like the fluid tick: after every edit path of the frame, so the leaves and orphaned
        // wood they scheduled re-derive together, and never while loading (UpdateLoading skips it)
        FrameProfiler.Begin(ProfileSection.LeafDecay);
        _leafDecay.Update((float)deltaTime, _chunkManager, _dropManager, _leaves);
        FrameProfiler.End(ProfileSection.LeafDecay);

        // Grass, mud, vines, melting snow and ice and the snowfall (RandomTickManager), after every other edit path like
        // the decay; the server journals what it changes to the clients, which never tick themselves
        FrameProfiler.Begin(ProfileSection.RandomTick);
        _randomTicks.Update((float)deltaTime, _chunkManager, Focus.Chunks, WeatheringInputs.Of(this));
        FrameProfiler.End(ProfileSection.RandomTick);

        // A client never grows anything itself: the server owns the world and broadcasts its cells
        if (!_clientMode)
            _saplings.Update((float)deltaTime, _chunkManager, _growTree ??= TryGrowTree);

        // After the fluid tick, so every edit path of the frame precedes the autosave. The one
        // Save span in the codebase, entered here only and never nested inside another section.
        FrameProfiler.Begin(ProfileSection.Save);
        Persistence.UpdateAutosave(deltaTime);
        FrameProfiler.End(ProfileSection.Save);

        UpdateHud((float)deltaTime);

        // Water is aimed through unless the held item is out to scoop it, so a pond never
        // stops the player targeting the block under it
        FrameProfiler.Begin(ProfileSection.Raycast);
        LeftClick.UpdateSelection();
        FrameProfiler.End(ProfileSection.Raycast);
    }

    // Ages everything the HUD shows for a while; the singleplayer frame and a client's share it, so nothing fades in one
    // and stays up in the other
    private void UpdateHud(float deltaTime)
    {
        _hotbarPops.Update(Inventory, deltaTime);
        _hotbarName.Update(Inventory, deltaTime);
        DamageNumbers.Update(deltaTime);
        if (Discoveries.Update(Inventory) is { } found) Toast.Show(found);
        Toast.Update(deltaTime);
        PickupFeed.Update(deltaTime);
        LocalPlayer.UpdateQuestToasts(deltaTime);
        _hitMarker.Update(deltaTime);
    }

    /// <summary>
    /// The <see cref="WorldPhase.Loading"/> frame: streaming only. Chunks and far LOD stream and
    /// upload under the loading budgets, the spawn settles and freshly loaded water wakes, but
    /// there is no camera physics (unloaded cells read as air and the player would fall), no
    /// health, mobs, drops, fluid tick, autosave or raycast. The gate's sphere walk runs only
    /// here, never in the Playing hot path.
    /// </summary>
    private void UpdateLoading(double deltaTime)
    {
        FrameProfiler.Begin(ProfileSection.Player);
        LocalPlayer.UpdateArrival(_chunkManager, deltaTime);
        FrameProfiler.End(ProfileSection.Player);

        // After the spawn settled this frame; the chunk update times itself, as ChunkUnload /
        // ChunkApply / ChunkDirty
        UpdateFocus();
        _chunkManager.Update(Focus.Chunks);

        UpdateLod(deltaTime);

        FrameProfiler.Begin(ProfileSection.FluidWake);
        _fluidManager.WakeLoadedChunks(_chunkManager);
        FrameProfiler.End(ProfileSection.FluidWake);

        var gateDone = _loadGate!.Update(_chunkManager, Camera.Position, deltaTime);
        if ((gateDone && LocalPlayer.SpawnSettled) || _loadGate.TimedOut)
            FinishLoading();
    }

    // The far LOD, as far out as this player's option says; a server draws none
    private void UpdateLod(double deltaTime)
    {
        FrameProfiler.Begin(ProfileSection.Lod);
        if (!_serverMode) _lodManager.DistantRadius = FarDistances.DistantRadius(GameSettings.FarDistance);
        // Near chunks come first: the far land makes room for them
        if (_chunkManager.TakeOutOfMemory()) _lodManager.ShedFarthest();
        _lodManager.Update(_chunkManager, deltaTime);
        FrameProfiler.End(ProfileSection.Lod);
    }

    /// <summary>
    /// The Loading -> Playing flip: the play budgets and mouse look come back, the saved lighting
    /// clock is applied against the clock as it stands now (so the day did not advance while
    /// loading), and the walk cycle forgets the preload position so the whole load never reads
    /// as one enormous step. The saved mobs and drops whose chunks the ready sphere already covers
    /// spawn here, before any manager has run; the rest keep waiting for their chunks.
    /// </summary>
    private void FinishLoading()
    {
        _chunkManager.MeshUploadBudget = StreamingConfig.MaxMeshUploadsPerFrame;
        _chunkManager.DirtyStartBudget = StreamingConfig.MaxDirtyChunksPerFrame;
        _lodManager.UploadBudget = StreamingConfig.MaxLodUploadsPerFrame;
        Camera.SuppressLook = false;
        if (Persistence.SavedPlayer?.LightingClock is { } clock)
            TimeOffset = clock - Now;
        Phase = WorldPhase.Playing;
        LocalPlayer.ForgetPreloadPosition();
        Persistence.RestorePendingEntities(0);
        Director.RefreshMobs();
        // The clock is applied and the capture no longer needs the saved one
        Persistence.ForgetSavedPlayer();
    }

    /// <summary>
    /// Saves and tears the world down so a second <see cref="World"/> (with any seed) can be built
    /// in this process. Main thread only, and blocking: up to
    /// <see cref="SaveConfig.WorkerStopJoinTimeoutMs"/> per worker thread, plus
    /// <see cref="SaveConfig.MeshDrainTimeoutMs"/> and
    /// <see cref="SaveConfig.SaveWriterShutdownTimeoutSeconds"/>.
    /// <list type="number">
    /// <item>The camera stops listening to the window and mouse.</item>
    /// <item>The generation and LOD workers are stopped and joined, the structure searches waited for
    /// (<see cref="Searches"/>) and the mesh runners drained
    /// FIRST, so the flush below sees a quiescent world and no thread can touch a chunk that is
    /// about to be freed.</item>
    /// <item><see cref="WorldPersistence.FlushAll"/> hands every edit, the player and the entities
    /// to the store, BEFORE <see cref="ChunkSaveStore.Shutdown"/>, since a store that stopped
    /// accepting drops every later write.</item>
    /// <item>Only when every join and the drain succeeded: every chunk and LOD slice goes back to
    /// the shared pools (<see cref="ChunkManager.ReleaseAll"/>, <see cref="LodManager.ReleaseAll"/>),
    /// the toppling-tree meshes are disposed and <see cref="WorldSeed.EndWorld"/> runs last. A
    /// timed-out join leaves all of that in place (freeing a slice a straggler may still write to
    /// would be worse) and the seed locked, until the next <see cref="WorldSeed.Apply(int, WorldGenProfile)"/> finds the
    /// straggler ended and does it then (<see cref="WorldSeed.FinishLater"/>).</item>
    /// <item><paramref name="renderManager"/>, when given, forgets its references into this world
    /// (<see cref="RenderManager.ForgetWorld"/>); its pools and programs stay alive.</item>
    /// </list>
    /// The World owns the store's shutdown: the caller must not shut it down again, and must give
    /// the next World a NEW <see cref="ChunkSaveStore"/> over the same folder. Idempotent: a
    /// repeated call returns the first result. False means a join, the drain or the writer timed
    /// out. Afterwards <see cref="Update"/> is a no-op and <see cref="WorldRenderer.Render"/> must
    /// not be called.
    /// </summary>
    public bool SaveAndDispose(RenderManager? renderManager = null)
    {
        if (Phase == WorldPhase.Disposed)
            return _disposeResult;

        Camera.Detach();
        var quiet = StopWorkers();
        Persistence.FlushAll();
        var written = _saveStore?.Shutdown(TimeSpan.FromSeconds(SaveConfig.SaveWriterShutdownTimeoutSeconds)) ?? true;

        if (quiet)
        {
            Release();
        }
        else
        {
            Log.Warn("World teardown: a worker or mesh build outlived its timeout; the world's chunks stay in place and the seed locked until it has ended");
            WorldSeed.FinishLater(() =>
            {
                if (!StopWorkers()) return false;
                Release();
                return true;
            });
        }

        renderManager?.ForgetWorld();
        Phase = WorldPhase.Disposed;
        _disposeResult = quiet && written;
        return _disposeResult;
    }

    // Stops and joins everything that reads this world's chunks or worldgen; false when something outlived its wait.
    // All are told first: a chunk worker may be waiting for a column a LOD worker is building.
    private bool StopWorkers()
    {
        _generationWorker.BeginStop();
        _lodManager.BeginStop();
        var genStopped = _generationWorker.Stop();
        var lodStopped = _lodManager.Stop();
        var searched = Searches.Stop(TimeSpan.FromMilliseconds(SaveConfig.MeshDrainTimeoutMs));
        var drained = _chunkManager.DrainMeshWork(TimeSpan.FromMilliseconds(SaveConfig.MeshDrainTimeoutMs));
        return genStopped && lodStopped && searched && drained;
    }

    // Only once StopWorkers returned true
    private void Release()
    {
        _chunkManager.ReleaseAll();
        _lodManager.ReleaseAll();
        foreach (var tree in _toppling)
            tree.Dispose();
        _toppling.Clear();
        WorldSeed.EndWorld();
    }

    public ChunkManager GetChunkManager() => _chunkManager;

    internal LodManager GetLodManager() => _lodManager;

    internal BlockDebrisSystem GetDebrisSystem() => _debris;
}
