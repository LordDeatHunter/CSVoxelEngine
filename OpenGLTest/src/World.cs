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
using VoxelEngine.Effects.Shows;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Interaction.Players;
using VoxelEngine.Player.Accounts;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Growing;
using VoxelEngine.Simulation.Landmarks;
using VoxelEngine.Simulation.Populations;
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
using VoxelEngine.UI.Hud.Passing;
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
    private readonly DropManager _dropManager = new();
    private readonly FallingBlockManager _falling = new();
    private readonly FluidManager _fluidManager = new();
    private readonly LeafDecayManager _leafDecay = new();
    private readonly RandomTickManager _randomTicks;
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

    // What the first SaveAndDispose returned, so a repeated call reports the same thing
    private bool _disposeResult;

    // Trees currently toppling over after their base log was mined
    private readonly List<TopplingTree> _toppling = [];

    // Other players on this client's server (multiplayer only); empty in singleplayer.
    private readonly List<RemotePlayer> _remotePlayers = [];

    // Null on the headless path (tests), where Now runs off the summed Update deltas instead
    private readonly IWindow? _window;

    // True for a dedicated server: no local player, a headless chunk manager and no far LOD.
    private readonly bool _serverMode;

    // True for a multiplayer client: no worldgen and no local simulation; chunks stream from the server.
    private readonly bool _clientMode;

    // Every airborne projectile to draw and mirror this frame: the player's throws followed by
    // the goblins' stones, rebuilt after both updated. Drawing only - hit tests stay per owner.
    private readonly List<ThrownProjectile> _projectiles = [];

    /// <summary>Every airborne projectile this frame (the draw list above): what a server sends its clients.</summary>
    internal IReadOnlyList<ThrownProjectile> Projectiles => _projectiles;

    /// <summary>The time every gameplay read goes through, and the lighting clock set off from it.</summary>
    internal WorldClock Clock { get; }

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

    /// <summary>The blocks falling apart as they break.</summary>
    internal BlockCrumbles Crumbles { get; }

    /// <summary>What a player in a dungeon is told of it (<see cref="DungeonHud"/>, the server's sessions); null on a
    /// client, which has no seed to find dungeons by.</summary>
    internal Simulation.Dungeons.Readouts.DungeonReadouts? DungeonReadouts { get; }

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

    /// <summary>The training dummies the players set up; a client's are mirrors.</summary>
    internal TrainingDummies Dummies { get; }

    /// <summary>The scenes players are taken to watch (the authoritative side runs them).</summary>
    public SceneStage Stage { get; } = new();

    /// <summary>Moves a player somewhere else for the game's own reasons (the authoritative side only).</summary>
    internal PlayerCarrier Carrier { get; }

    /// <summary>The webshot bow's temporary webs: strung and cleared where the world is authoritative, mirrored from the
    /// cells on a client; both draw them.</summary>
    internal TempWebs TempWebs { get; }

    /// <summary>The battle towers, pyramids, shrines, Lost Gardens, dens, igloos, nests and ent groves: what lives in the
    /// structures worldgen placed.</summary>
    internal WorldLandmarks Landmarks { get; }

    /// <summary>The staged effects of bosses, dungeons and gardens as this side shows them; null on a headless server.</summary>
    internal WorldShows? Shows { get; }

    /// <summary>What streams the world in round its players: the generation workers, the far LOD and the loading gate.</summary>
    internal WorldStreaming Streaming { get; }

    /// <summary>The block actions any player does, the local one or a server's: break, reap, place.</summary>
    internal PlayerActions Actions { get; }

    /// <summary>The trees that grow in play: the saplings on their clock and the ash and spells that hurry one.</summary>
    internal TreeTending Trees { get; }

    /// <summary>The waystones and what players do at them: discover, rename, travel.</summary>
    internal WaystoneVisits Waystones { get; }

    /// <summary>Every station and block entity players work at, and the frame that runs them.</summary>
    internal WorldStations Stations { get; }

    /// <summary>The world's draw: the frame's render passes in order and the HUD.</summary>
    internal WorldRenderer Renderer { get; }

    /// <summary>The player's hotbar; its selected slot decides what block placing puts down.
    /// A new survival player starts with nothing; creative mode grants from the catalog. On a
    /// server it belongs to no one: every connected player carries their own
    /// (<see cref="ServerPlayer.Inventory"/>).</summary>
    public Inventory Inventory { get; } = Inventory.Empty();

    /// <summary>
    /// Server mode: the connected players, owned by the server and read once a frame by the drop
    /// pickup, which credits each player's own inventory (flagging
    /// <see cref="ServerPlayer.InventoryChanged"/>). Empty, and ignored, outside server mode.
    /// </summary>
    public IReadOnlyList<ServerPlayer> ServerPlayers { get; set; } = Array.Empty<ServerPlayer>();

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

    /// <summary>The world's weather: the seeded cycle (and any <c>/weather</c> hold) where this world is
    /// authoritative, the server's reports on a client (<see cref="WeatherClock.Mirror"/>).</summary>
    public WeatherClock Weather { get; } = new(WorldGenerationConfig.Seed);

    /// <summary>The weather at the lighting clock.</summary>
    public WeatherState WeatherNow => Weather.At(Clock.LightingTime);

    /// <summary>Which player an inventory or a blow belongs to, for the quests, toasts and snapshots they are owed.</summary>
    internal PlayerAccounts Accounts { get; }

    /// <summary>What the HUD shows for a while: toasts, pickups, damage numbers, the hit marker.</summary>
    internal HudState Hud { get; }

    /// <summary>The structure the local player's book outlines in the world, seen by them alone and only while a book is
    /// held.</summary>
    internal Interaction.Ghosts.MultiblockGhost Ghost { get; } = new();

    /// <summary>The big machine the local player picked in the crafting list and has yet to set down.</summary>
    internal Interaction.Ghosts.SiteGhost SiteGhost { get; } = new();

    /// <summary>Where the world is in its lifecycle (see <see cref="WorldPhase"/>).</summary>
    public WorldPhase Phase { get; private set; }

    /// <summary>Whether the full game runs: input, physics, mobs, fluids and autosave.</summary>
    public bool IsPlaying => Phase == WorldPhase.Playing;

    /// <summary>False only while the world is still <see cref="WorldPhase.Loading"/>.</summary>
    public bool IsLoaded => Phase != WorldPhase.Loading;

    /// <summary>Live item drops lying in (or flying through) the world.</summary>
    public IReadOnlyList<ItemDrop> Drops => _dropManager.Drops;

    /// <summary>Whatever has a fuse burning, a client's copies of the server's included.</summary>
    public ExplosionManager Explosions { get; } = new();

    /// <summary>How the blasts and lit fuses look and sound; on a server, the blasts to send.</summary>
    internal ExplosiveEffects ExplosiveEffects { get; }
    private readonly BlastHarm _blastHarm;

    /// <summary>Live falling sand/gravel cubes.</summary>
    public IReadOnlyList<FallingBlock> Falling => _falling.Falling;

    /// <summary>Every kind's mob manager and its live mobs.</summary>
    internal MobPopulations Populations { get; }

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
        WorldStreaming? streaming = null;
        var worldBegan = false;
        try
        {
            WorldSeed.BeginWorld();
            worldBegan = true;
            if (saveStore != null) WithheldDenSave.Load(saveStore);
            _window = window;
            Clock = new WorldClock(window, clientMode);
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
            Hud = new HudState(this);
            Accounts = new PlayerAccounts(this, _health);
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
            Stations = new WorldStations(this, _chunkManager, _fluidManager, _dropManager, _debris);
            // The burning stations keep mob spawns off the ground they light (MobSpawner.IsLitByManMadeLight)
            _chunkManager.Burning = Fires;
            _chunkManager.Campfires = Stations.Campfires;
            _chunkManager.HazardSearches = new HazardBudget();
            _chunkManager.ManMadePointLights = new StationPointLights(Stations.Campfires, Stations.Kilns, Stations.Smithing);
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
            Streaming = streaming = new WorldStreaming(this, _chunkManager, lodGeometry);
            Populations = new MobPopulations(_chunkManager, _mobs, SpellFx.Emit, serverMode, clientMode);
            // The per-job components: each only stores its references here and reads this world lazily
            Strikes = new MobStrikes(this, _debris, Sounds, serverMode);
            Shrapnel = new BoneShrapnel(this, _chunkManager, _debris, serverMode);
            Swarms = new SwarmManager(this, _chunkManager, clientMode);
            Ambient = new AmbientEffects(this, _chunkManager, _fire, _torchFire, _bubbles, _debris, _dropManager,
                _falling, Explosions, _mobs, _projectiles, serverMode, Stations.Campfires, Stations.Kilns, Populations.GoblinManager);
            if (!serverMode) _fallSpray = new FallSpray(_chunkManager, _fire, Sounds);
            _dropManager.InstanceLoot = (id, cell) => Stations.Lanterns.DropRemoved(id, cell, _dropManager)
                                                        || Electricity!.Batteries.DropRemoved(id, cell, _dropManager)
                                                        || Stations.Smithing.Barrels.DropRemoved(id, cell, _dropManager);
            _dropManager.UpgradeLoot = (id, cell, state, upgrade) => Interactions?.Upgrades.TakeLoot(id, cell, state, upgrade);
            Crumbles = new BlockCrumbles(_chunkManager, _debris, () => Camera.Position, serverMode);
            Explosions.Crumbles = Crumbles;
            Explosions.Bodies = _mobs;
            Explosions.Barrels = Stations.Smithing.Barrels;
            ExplosiveEffects = new ExplosiveEffects(this, _fire, _debris, serverMode);
            _blastHarm = new BlastHarm(this, serverMode);
            Edits = new BlockEditor(this, _chunkManager, _debris, _dropManager, Stations.Campfires, Stations.Querns, Stations.Kilns, Stations.Casting,
                _fluidManager, _leafDecay, _leaves, _falling, _toppling, clientMode, serverMode);
            if (!clientMode)
            {
                _falling.PopUnsupported = Edits.PopUnsupportedAt;
                _falling.Strike = new FallingBlockStrikes(this, serverMode).Strike;
            }
            Carrier = new PlayerCarrier(this);
            // Built before the persistence, whose constructor restores the stations (towers included)
            Landmarks = new WorldLandmarks(this, _chunkManager, _fluidManager, _leafDecay, _falling, _dropManager);
            // Built before the persistence, which restores the webs still standing
            TempWebs = new TempWebs(_chunkManager, clientMode ? null : _fluidManager, !clientMode)
            {
                Refused = Landmarks.Gardens.RefusesPlacing,
            };
            if (!clientMode) DungeonReadouts = Simulation.Dungeons.Readouts.DungeonReadouts.Of(this, Populations.CaveMobManager);
            if (!serverMode)
            {
                Shows = new WorldShows(this, _chunkManager, _debris, _fire, _leaves);
                Stage.Watching += (_, shots) => Camera.Scene.Show(shots);
            }
            Dummies = new TrainingDummies(this, _chunkManager, serverMode);
            Actions = new PlayerActions(this, _chunkManager);
            Trees = new TreeTending(this, _chunkManager, _fluidManager, _leafDecay, _falling);
            Waystones = new WaystoneVisits(this, _chunkManager);
            LeftClick = new LeftClickAction(this, _chunkManager, _debris, _leaves, Hud.HitMarker, _mobs, clientMode);
            Placer = new BlockPlacer(this, _chunkManager, _falling, Stations.Querns, _fluidManager, _leafDecay, _debris,
                clientMode, serverMode);
            Wheels = new WheelEdits(this, _chunkManager, _falling, _fluidManager, _leafDecay, _dropManager, clientMode);
            Throws = new ThrowAction(this, _chunkManager, _dropManager, Populations.GoblinManager, Populations.HellMobManager, Populations.CaveMobManager, Populations.SkeletonManager, Populations.SkeletonKingManager,
                Populations.SandwormManager, Populations.WildlifeManager, _mobs, _projectiles, clientMode, serverMode ? null : _leaves, Populations.SkyMobManager);
            DoorSwings = new DoorSwings(_chunkManager);
            BellSwings = new BellSwings(_chunkManager);
            Fishing = new FishingManager(Accounts.FlagInventoryChanged);
            Interactions = new BlockInteractions(this, _chunkManager, _dropManager, Stations.Campfires, Stations.Querns, Stations.Kilns,
                Stations.Casting, _fluidManager, _leafDecay);
            ItemUse = new WorldItemUse(this, _chunkManager, _dropManager, _fluidManager, _leafDecay, _falling,
                Explosions, Stations.Campfires, Stations.Kilns, _health, Hud.HotbarPops, _debris, clientMode, serverMode);
            Scans = new Magic.Book.BookScans(this);
            RightClick = new RightClickAction(this, clientMode);
            Rides = new Player.Riding.Rides(this, clientMode, serverMode);
            Railway = new Railway.RailwaySystem(this, _chunkManager, Stations.Power, clientMode, serverMode);
            Electricity = new Electricity.ElectricitySystem(this, _chunkManager, Stations.Power, Stations.Kilns, clientMode, serverMode);
            RightClick.Taming.Mount = Rides.TryMount;
            if (Populations.WildlifeManager != null) Populations.WildlifeManager.RiderStrike = Rides.StrikeForRider;
            Caster = new SpellCaster(this, clientMode);
            StaffTips = new Magic.Tip.StaffTips(this);
            ClientMirror = new ClientMirror(this, _chunkManager, _dropManager, Explosions, _falling, Populations.SlimeManager, Populations.GoblinManager, Populations.HellMobManager,
                Populations.SkyMobManager, Populations.WildlifeManager, Populations.CaveMobManager, Populations.SkeletonManager, Populations.SkeletonKingManager, Populations.SandwormManager, Populations.GardenBossManager, Stations.Campfires, Stations.Querns, Stations.Kilns, Stations.Casting, _debris, _health, _remotePlayers, clientMode, serverMode);
            Persistence = new WorldPersistence(this, saveStore, _chunkManager, _dropManager, Populations.SlimeManager, Populations.GoblinManager, Populations.HellMobManager, Populations.SkyMobManager, Populations.WildlifeManager, Populations.CaveMobManager, Populations.SkeletonManager,
                Populations.SkeletonKingManager, Populations.SandwormManager, _health, serverMode, savedPlayer, savedEntities, Stations.Campfires, Stations.Querns, Stations.Kilns, Stations.Casting, savedStations,
                new InFlightSaves(Explosions, _falling, Throws.Thrown, _toppling));
            // A tamed animal out of every player's play is set aside whole, never faded (a client mirrors only)
            if (!clientMode && Populations.WildlifeManager != null)
            {
                Populations.WildlifeManager.ParkTamed = Persistence.Park;
                Populations.WildlifeManager.CatchUp.Recall = (key, at) => Persistence.RecallParked(key, at, companionsOnly: true);
            }
            Pickup = new DropPickup(this, _dropManager, _chunkManager, Populations.GoblinManager, _fire, serverMode, clientMode);
            // Status effects convert cells only where the world is authoritative: a client's effects
            // are mirrors, and the server's writes reach it through the journal
            var statusBlocks = clientMode
                ? null
                : new StatusEffectBlockWriter(_chunkManager, _fluidManager, _leafDecay, _falling) { Fires = Fires, FireHost = FireHost };
            Director = new MobDirector(this, _chunkManager, _dropManager, Populations.SlimeManager, Populations.GoblinManager, Populations.HellMobManager, Populations.SkyMobManager, Populations.CaveMobManager, Populations.SkeletonManager, Populations.SkeletonKingManager, Populations.SandwormManager, Populations.GardenBossManager,
                _debris, serverMode ? null : _fire, _health, _mobs, serverMode, clientMode, statusBlocks, Stations.Campfires,
                Populations.Caps, Populations.WildlifeManager);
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
            WorldSoundHooks.Wire(Sounds, serverMode, clientMode, ChestLids, DoorSwings, BellSwings, Explosions, Populations.SlimeManager, Populations.WildlifeManager, Stations.Querns,
                Stations.Smithing.Bellows);
            Renderer = new WorldRenderer(this, _window, _chunkManager, Streaming.Lod, _dropManager, Explosions, _falling,
                Populations.GoblinManager, Stations.Campfires, Stations.Querns, Stations.Kilns, Stations.Casting, _toppling, _projectiles, _remotePlayers, _debris,
                _leaves, _fire, _lavaFire, _torchFire, _bubbles, _sliceTrails, _health, Hud.HotbarName, Hud.HotbarPops);

            // A store means a real world opened from (or created into) a save: it streams first and
            // plays once the chunks around the player are there. Larger, still bounded budgets
            // speed the stream up without letting any one frame spike.
            Phase = saveStore != null ? WorldPhase.Loading : WorldPhase.Playing;
            if (Phase == WorldPhase.Loading)
            {
                Streaming.BeginLoading();
                Camera.SuppressLook = true;
            }

            // The chop damage of natural trunks, before any chunk meshes so the first meshes already show it;
            // a client's come from its server instead (BlockDamageCodec)
            if (!clientMode)
                if (WoodDamageSaveReader.Read(_saveStore) is { } savedDamage)
                    _chunkManager.ChopDamage.Import(savedDamage);

            Streaming.Start(_saveStore?.WorldDirectory);
            Director.RefreshMobs();
        }
        catch
        {
            // Nothing else will ever tear this world down, so stop what was started and end it
            // here; a worker that outlived its join keeps the seed locked instead.
            var joined = streaming?.StopThreads() ?? true;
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
        _sliceTrails.Update(Clock.Now, Player, held, Camera.Position, Camera.PlayerYaw, Camera.Pitch,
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

    /// <summary>The local player's magnifying glass: its search term and the chests that hold a match.</summary>
    internal ChestFilter ChestFilter { get; } = new();

    /// <summary>The drop manager, for the interactions that hand an item back as a drop when the pool is full.</summary>
    internal DropManager DropSpawner => _dropManager;

    /// <summary>The felled trees still falling, for the save (<see cref="Saves.InFlightSaves"/>).</summary>
    internal IReadOnlyList<TopplingTree> Toppling => _toppling;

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

    /// <summary>Whether this world is a multiplayer client's mirror (the server decides outcomes).</summary>
    internal bool IsClientMode => _clientMode;

    /// <summary>Whether this world is a dedicated server's (no local player of its own).</summary>
    internal bool IsServerMode => _serverMode;

    /// <summary>The world's random tick (grass, mud, vines), for a test to force a cell's tick.</summary>
    internal RandomTickManager RandomTicks => _randomTicks;

    /// <summary>The blocks on fire: ask <c>Fires.IsBurning(x, y, z)</c> whether a block burns.</summary>
    public Simulation.Fire.BlockFireManager Fires { get; } = new();

    private Simulation.Fire.WorldFireHost? _fireHost;

    /// <summary>What a block fire does to this world (the burn-away break path, a lit fuse); the authoritative side's.</summary>
    internal Simulation.Fire.IFireHost FireHost => _fireHost ??= new Simulation.Fire.WorldFireHost(this, _chunkManager, _dropManager);

    /// <summary>The edits of the big wheels: placed whole, taken down whole, and an old one made whole.</summary>
    internal WheelEdits Wheels { get; }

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
        Streaming.Update(deltaTime);
        LocalPlayer.ApplyGear(simulatesMana: false);
        LocalPlayer.UpdateCraftingStations((float)deltaTime);
        // A waystone trip the server landed stays put until this side's chunks there are in
        Waystones.Travel.Update(deltaTime);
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
        Stations.Power.Update((float)deltaTime, _chunkManager, authoritative: false);
        Stations.Machines.UpdateMirror((float)deltaTime, _chunkManager, Stations.Power);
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
        _leaves.Update((float)deltaTime, Camera.RenderEye, _chunkManager, windTime: Clock.LightingTime);
        _debris.Update((float)deltaTime, _chunkManager);
        Crumbles.Update((float)deltaTime);
        Landmarks.Statues.Animate((float)deltaTime);
        Stations.AnimateMirrors((float)deltaTime);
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
        Populations.AnimateMirrors((float)deltaTime, _debris, _chunkManager, DayCycle.NightFactor(Clock.LightingTime));
        Dummies.AnimateMirrors((float)deltaTime);
        // The server's primed blocks, lit sticks and falling cubes glide on between its snapshots, and a falling cube shoves this
        // client's own body aside as in singleplayer
        Explosions.AnimateMirrors((float)deltaTime, _chunkManager);
        ExplosiveEffects.UpdateFuses((float)deltaTime, Explosions);
        _falling.AnimateMirrors((float)deltaTime, _chunkManager);
        foreach (var block in _falling.Falling)
            Camera.PushOutOf(block.Position, FallingBlock.HalfExtent, _chunkManager);
        Populations.ForestEntManager?.KeepOut(Camera, _chunkManager);
        // A tree the server felled falls here as a cosmetic copy (BlockEditor.MirrorFell): no drops, no strikes
        Edits.UpdateToppling((float)deltaTime);
        Ambient.UpdateSprites((float)deltaTime);
        Ambient.UpdateStatusParticles((float)deltaTime);
        Ambient.UpdateBloomClouds((float)deltaTime);
        Ambient.UpdateCaveMotes((float)deltaTime, LocalPlayer.EyeCaveBiome);
        Ambient.UpdateSurfaceMotes((float)deltaTime, LocalPlayer.EyeSurfaceBiome, LocalPlayer.EyeCaveBiome,
            CritterHoursRule.Admits(CritterHours.Day, DayCycle.NightFactor(Clock.LightingTime)));
        Ambient.UpdateBossEffects((float)deltaTime);
        Shows!.Update((float)deltaTime);
        Ambient.GatherStationFires((float)deltaTime);
        Ambient.AddGoblinTorches();
        _fire.Update((float)deltaTime, Ambient.FireCells, Camera.RenderEye, wind: Wind.Direction(Clock.LightingTime));
        Ambient.UpdateTorchFlames((float)deltaTime, Wind.Direction(Clock.LightingTime));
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

        Hud.Update((float)deltaTime);
        // The pool itself is the server's (ClientMirror.ApplyNetworkHealth mirrors it); only the
        // damage flash fades here
        _health.Update((float)deltaTime);

        FrameProfiler.Begin(ProfileSection.Raycast);
        LeftClick.UpdateSelection();
        FrameProfiler.End(ProfileSection.Raycast);
    }

    /// <summary>
    /// One gameplay frame. Each block of work runs under its own profiler section; the autosave
    /// runs under <see cref="ProfileSection.Save"/>, which never nests inside another section.
    /// While <see cref="WorldPhase.Loading"/> only the streaming runs (<see cref="UpdateLoading"/>),
    /// and once <see cref="WorldPhase.Disposed"/> it does nothing.
    /// </summary>
    public void Update(double deltaTime, IKeyboard? keyboard)
    {
        Clock.AdvanceHeadless(deltaTime);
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
        Waystones.Travel.Update(deltaTime);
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
        Streaming.Update(deltaTime);

        FrameProfiler.Begin(ProfileSection.Entities);

        // Saved mobs and drops whose chunk has streamed in since the flip; RefreshMobs below
        // picks the new mobs up this same frame. Returns at once, once nothing is pending.
        Persistence.RestorePendingEntities(deltaTime);

        Pickup.Update(deltaTime);

        Explosions.Update((float)deltaTime, _chunkManager, _dropManager, _fluidManager, _falling, _leaves, _leafDecay);
        Stations.CharcoalPiles.Update((float)deltaTime, _chunkManager, _dropManager, _fluidManager, _leafDecay, _falling);
        // The fire's own tick of the burning blocks: each burns through, spreads or is rained out
        Fires.Update((float)deltaTime, _chunkManager, FireHost, WeatheringInputs.Of(this), Random.Shared);
        // Every blast this frame hurts and shoves the players and mobs in range, and is shown (a server sends it on)
        foreach (var blast in Explosions.Blasts)
        {
            ExplosiveEffects.Show(blast);
            _blastHarm.Strike(blast);
            Populations.MakeNoise(blast.Center, TRexConfig.BlastNoiseBlocks * MathF.Max(1f, blast.Size));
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
        _leaves.Update((float)deltaTime, Camera.RenderEye, _chunkManager, windTime: Clock.LightingTime);
        _debris.Update((float)deltaTime, _chunkManager);
        Crumbles.Update((float)deltaTime);
        Stations.Update((float)deltaTime);
        ChestLids.Update((float)deltaTime, ChestPanel.OpenCell);
        ChestFilter.Update((float)deltaTime, Inventory, Stations.Chests, _chunkManager, Camera.Position);
        // A door moves whoever stands where it comes to rest: the mobs and drops here, and the local body (a server's
        // players move their own, each on its client)
        DoorSwings.Update((float)deltaTime);
        DoorPush.PushBodies(DoorSwings.Active, Mobs, _dropManager.Drops, _chunkManager);
        if (!_serverMode)
            DoorPush.PushPlayer(DoorSwings.Active, Camera, _chunkManager);
        DoorSwings.Release(Director.RefreshTargets(), Mobs);
        BellSwings.Update((float)deltaTime);
        Waystones.Registry.Update(_chunkManager);
        Searches.Poll();
        Stations.UpdateMetalworks((float)deltaTime);
        if (!_serverMode) _tapDrips.Update((float)deltaTime, this);
        _fallSpray?.Update((float)deltaTime, Camera.RenderEye);
        if (!_serverMode) MilkStream.Update((float)deltaTime, this);
        Ambient.GatherStationFires((float)deltaTime);
        Ambient.AddGoblinTorches();
        // The lighting clock (window time plus VOXEL_TIME), so the smoke blows the way the leaves lean
        var wind = Wind.Direction(Clock.LightingTime);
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
        if (!_serverMode) Populations.ForestEntManager?.KeepOut(Camera, _chunkManager);

        // The mobs: their targets, the slime and goblin updates and the damage they deal (MobDirector)
        Director.Update(deltaTime);
        TempWebs.Update((float)deltaTime, _mobs);
        // After the fish moved; the local angler's eye is refreshed for the line's reach (a server's players carry theirs)
        if (!_serverMode) LocalPlayer.LocalContext();
        Fishing.Update((float)deltaTime, _chunkManager, Populations.Wildlife, _dropManager);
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
            Ambient.UpdateCaveMotes((float)deltaTime, LocalPlayer.EyeCaveBiome);
            Ambient.UpdateSurfaceMotes((float)deltaTime, LocalPlayer.EyeSurfaceBiome, LocalPlayer.EyeCaveBiome,
                CritterHoursRule.Admits(CritterHours.Day, DayCycle.NightFactor(Clock.LightingTime)));
            Ambient.UpdateBossEffects((float)deltaTime);
            Shows!.Update((float)deltaTime);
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
        _randomTicks.Update((float)deltaTime, _chunkManager, Streaming.Focus.Chunks, WeatheringInputs.Of(this));
        FrameProfiler.End(ProfileSection.RandomTick);

        // A client never grows anything itself: the server owns the world and broadcasts its cells
        if (!_clientMode)
            Trees.Update((float)deltaTime);

        // After the fluid tick, so every edit path of the frame precedes the autosave. The one
        // Save span in the codebase, entered here only and never nested inside another section.
        FrameProfiler.Begin(ProfileSection.Save);
        Persistence.UpdateAutosave(deltaTime);
        FrameProfiler.End(ProfileSection.Save);

        Hud.Update((float)deltaTime);

        // Water is aimed through unless the held item is out to scoop it, so a pond never
        // stops the player targeting the block under it
        FrameProfiler.Begin(ProfileSection.Raycast);
        LeftClick.UpdateSelection();
        FrameProfiler.End(ProfileSection.Raycast);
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
        Streaming.Update(deltaTime);

        FrameProfiler.Begin(ProfileSection.FluidWake);
        _fluidManager.WakeLoadedChunks(_chunkManager);
        FrameProfiler.End(ProfileSection.FluidWake);

        var gateDone = Streaming.UpdateLoadGate(deltaTime);
        if ((gateDone && LocalPlayer.SpawnSettled) || Streaming.LoadTimedOut)
            FinishLoading();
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
        Streaming.EndLoading();
        Camera.SuppressLook = false;
        if (Persistence.SavedPlayer?.LightingClock is { } clock)
            Clock.TimeOffset = clock - Clock.Now;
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
        var quiet = Streaming.Stop();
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
                if (!Streaming.Stop()) return false;
                Release();
                return true;
            });
        }

        renderManager?.ForgetWorld();
        Phase = WorldPhase.Disposed;
        _disposeResult = quiet && written;
        return _disposeResult;
    }

    // Only once StopWorkers returned true
    private void Release()
    {
        Streaming.ReleaseAll();
        foreach (var tree in _toppling)
            tree.Dispose();
        _toppling.Clear();
        WorldSeed.EndWorld();
    }

    public ChunkManager GetChunkManager() => _chunkManager;

    internal BlockDebrisSystem GetDebrisSystem() => _debris;
}
