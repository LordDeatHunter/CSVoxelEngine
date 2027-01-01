using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Player;
using VoxelEngine.Electricity.Saves;
using VoxelEngine.Railway.Saves;
using VoxelEngine.Saves.Waypoints;
using VoxelEngine.Simulation.Populations;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Saves;

/// <summary>
/// A world's persistence: the autosave pass, the full flush a teardown runs, the player and
/// entities captured for the save store, and the saved mobs and drops restored as their chunks
/// load. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WorldPersistence
{
    private readonly World _world;
    private readonly ChunkSaveStore? _saveStore;
    private readonly ChunkManager _chunkManager;
    private readonly DropManager _dropManager;
    private readonly SlimeManager? _slimes;
    private readonly GoblinManager? _goblins;
    private readonly HellMobManager? _hellMobs;
    private readonly SkyMobManager? _skyMobs;
    private readonly WildlifeManager? _wildlife;
    private readonly CaveMobManager? _caveMobs;
    private readonly SkeletonManager? _skeletons;
    private readonly SkeletonKingManager? _kings;
    private readonly SandwormManager? _sandworms;
    private readonly PlayerHealth _health;
    private readonly bool _serverMode;
    // The local player's waypoints; none on a server
    private readonly WaypointKeeper? _waypoints;
    private readonly CampfireManager _campfires;
    private readonly QuernManager _querns;
    private readonly KilnManager _kilns;
    private readonly CastingManager _casting;

    private WorldPhase Phase => _world.Phase;
    private double LightingTime => _world.Clock.LightingTime;
    private Camera Camera => _world.Camera;
    private Inventory Inventory => _world.Inventory;
    private IReadOnlyList<Slime> Slimes => _world.Populations.Slimes;
    private IReadOnlyList<Goblin> Goblins => _world.Populations.Goblins;
    private IReadOnlyList<HellMob> HellMobs => _world.Populations.HellMobs;
    private IReadOnlyList<SkyMob> SkyMobs => _world.Populations.SkyMobs;
    private IReadOnlyList<CaveMob> CaveMobs => _world.Populations.CaveMobs;
    private IReadOnlyList<Skeleton> Skeletons => _world.Populations.Skeletons;
    private IReadOnlyList<SkeletonKing> SkeletonKings => _world.Populations.SkeletonKings;
    private IReadOnlyList<Sandworm> Sandworms => _world.Populations.Sandworms;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;

    internal WorldPersistence(World world, ChunkSaveStore? saveStore, ChunkManager chunkManager,
        DropManager dropManager, MobPopulations populations, PlayerHealth health, bool serverMode,
        PlayerSaveData? savedPlayer, EntitySaveData? savedEntities, WorldStations stations,
        StationSaveData? savedStations, InFlightSaves inFlight)
    {
        _world = world;
        _inFlight = inFlight;
        _inFlight.Load(savedEntities);
        _campfires = stations.Campfires;
        _querns = stations.Querns;
        _kilns = stations.Kilns;
        _casting = stations.Casting;
        RestoreStations(savedStations, saveStore);
        _saveStore = saveStore;
        _chunkManager = chunkManager;
        _dropManager = dropManager;
        _slimes = populations.SlimeManager;
        _goblins = populations.GoblinManager;
        _hellMobs = populations.HellMobManager;
        _skyMobs = populations.SkyMobManager;
        _wildlife = populations.WildlifeManager;
        _wildlife?.DireBoars.Restore(savedEntities?.BoarKills ?? 0);
        _wildlife?.TRexes.Restore(savedEntities?.DinosaurKills ?? 0);
        _caveMobs = populations.CaveMobManager;
        _skeletons = populations.SkeletonManager;
        _kings = populations.SkeletonKingManager;
        _sandworms = populations.SandwormManager;
        _health = health;
        _serverMode = serverMode;
        _savedPlayer = savedPlayer;
        if (serverMode)
        {
            // The camera is the server's chunk focus, not a player: the player.json this world
            // was opened with is kept and written back unchanged (see CapturePlayer), so a
            // survival world hosted once does not reopen in creative flight at the centroid.
            _hostedPlayer = _savedPlayer;
        }
        else
        {
            _waypoints = new WaypointKeeper(world.LocalPlayer.Waypoints, saveStore);
            _waypoints.Load();
        }
        var skippedNullRecords = 0;
        if (savedEntities?.Mobs != null)
            foreach (var mob in savedEntities.Mobs)
                if (mob == null)
                    skippedNullRecords++;
                else
                    _pendingMobs.Add(mob);
        if (savedEntities?.Drops != null)
            foreach (var drop in savedEntities.Drops)
                if (drop == null)
                    skippedNullRecords++;
                else
                    _pendingDrops.Add(drop);
        if (skippedNullRecords > 0)
            Log.Warn($"Entity save: skipped {skippedNullRecords} null record(s) before restore");
    }

    /// <summary>The player.json this world was opened with, until the Loading -> Playing flip forgets it.</summary>
    internal PlayerSaveData? SavedPlayer => _savedPlayer;

    /// <summary>Forgets the saved player once the flip has applied its lighting clock.</summary>
    internal void ForgetSavedPlayer() => _savedPlayer = null;

    /// <summary>Advances the autosave clock and runs an autosave pass when it is due; nothing without a save store.</summary>
    internal void UpdateAutosave(double deltaTime)
    {
        _waypoints?.SaveIfChanged();
        if (_saveStore != null)
        {
            _autosaveTimer += deltaTime;
            if (_autosaveTimer >= SaveConfig.AutosaveIntervalSeconds)
                Autosave();
        }
    }

    /// <summary>A connected client's map cache file (<see cref="ClientMapCache.PathFor"/>), set by the session that built
    /// the client world; null for every other world, which keeps its map in its save store.</summary>
    internal string? ClientMapPath { get; private set; }

    /// <summary>This client world's caches are the ones of <paramref name="mapPath"/>: its explored map goes there and its
    /// waypoints are read from beside it.</summary>
    internal void OpenClientCache(string mapPath)
    {
        ClientMapPath = mapPath;
        _waypoints?.OpenBeside(mapPath);
    }

    /// <summary>This client world writes no cache any more.</summary>
    internal void CloseClientCache()
    {
        ClientMapPath = null;
        _waypoints?.CloseFile();
    }

    /// <summary>A connected client's autosave: on the autosave interval its explored map, if it changed, is written to its
    /// <see cref="ClientMapPath"/> (encoded off the main thread, like <see cref="SaveMapIfChanged"/>). Nothing without one.</summary>
    internal void UpdateClientMapCache(double deltaTime)
    {
        if (ClientMapPath == null) return;
        _waypoints?.SaveIfChanged();
        _autosaveTimer += deltaTime;
        if (_autosaveTimer < SaveConfig.AutosaveIntervalSeconds) return;
        _autosaveTimer = 0;
        SaveClientMapIfChanged(wait: false);
    }

    // The client twin of SaveMapIfChanged: the same list-then-encode, written to the client's cache file
    private void SaveClientMapIfChanged(bool wait)
    {
        if (ClientMapPath is not { } path || _world.Renderer.Map is not { } map)
            return;
        if (_mapSave is { IsCompleted: false })
        {
            if (!wait) return;
            _mapSave.Wait();
        }
        if (map.ExploredVersion == _mapVersionSaved)
            return;
        var tiles = map.ExportExplored();
        _mapVersionSaved = map.ExploredVersion;
        if (wait)
            ClientMapCache.Write(path, tiles);
        else
            _mapSave = Task.Run(() => ClientMapCache.Write(path, tiles));
    }

    // The player.json this world was opened with, kept until the Loading -> Playing flip has
    // applied its lighting clock; null when the world has no saved player
    private PlayerSaveData? _savedPlayer;

    // Server mode only: the player.json the hosted world was opened with (null for a new world),
    // kept for the whole session because the server camera is no player and must never be saved
    // as one. CapturePlayer writes it back with only the clock refreshed (players keep their own
    // inventories, see ServerPlayer).
    private readonly PlayerSaveData? _hostedPlayer;

    // Saved mobs and drops (entities.json) not spawned yet: each waits for its chunk to load,
    // and ordinary entries expire after EntityRestoreTimeoutSeconds; owned instance drops keep waiting
    private readonly List<EntitySaveData.MobData> _pendingMobs = [];
    private readonly List<EntitySaveData.DropData> _pendingDrops = [];
    // The primed blocks, falling blocks, throws and felled trees in flight (saved, and resumed once their chunks load)
    private readonly InFlightSaves _inFlight;
    private double _entityRestoreTimer;

    // The saved skeletons of tower floors a restore timeout discarded, owed back to their floors with the spot each
    // was saved at (TakeDiscardedTowerSkeletons), so a reload never opens a door early
    private readonly List<OwedSkeleton> _discardedTowerSkeletons = [];

    // Scratch for CaptureEntities' nearest-first drop order, reused across saves
    private readonly List<(float dist2, ItemDrop drop)> _dropSort = [];

    // Seconds since the last completed autosave pass
    private double _autosaveTimer;

    // WoodDamage.Version when wood-damage.bin was last enqueued; 0 is a store nothing ever changed, which writes nothing
    private int _woodDamageVersionSaved;

    // MapTracker.ExploredVersion when map.bin was last snapshotted (0: a map that never changed writes nothing), and the
    // autosave's encode of it still running off the main thread, if any
    private int _mapVersionSaved;
    private Task? _mapSave;

    /// <summary>
    /// Spawns every pending saved mob and drop whose chunk is loaded, through the managers' own
    /// spawn paths, and restores its health, facing and motion. Each waits for its chunk because
    /// an entity restored over an unloaded chunk would fall through air (slimes, goblins and drops
    /// all read unloaded cells as air). A restore is a forced spawn: it may pass the natural mob cap
    /// but a mob waits the same way while the hard cap (<see cref="MobConfig.MobHardCap"/>,
    /// which sizes the healthbar buffers) is full, so an over-full save never overfills the world
    /// and loses nothing, since pending entries are re-saved. An unknown entity kind or item name, or a record with no
    /// position, is dropped with one warning per pass. After
    /// <see cref="SaveConfig.EntityRestoreTimeoutSeconds"/> of play whatever is still
    /// pending is discarded except owned instance drops, which keep waiting and are re-saved.
    /// Main thread, Playing only; nothing pending costs one check.
    /// </summary>
    internal void RestorePendingEntities(double deltaTime)
    {
        if (_pendingMobs.Count == 0 && _pendingDrops.Count == 0 && !_inFlight.HasPending)
            return;
        _entityRestoreTimer += deltaTime;
        List<string>? dropped = null;
        if (_inFlight.RestorePending(_chunkManager, _entityRestoreTimer >= SaveConfig.EntityRestoreTimeoutSeconds) is > 0 and var lost)
            (dropped ??= []).Add($"{lost} primed blocks or falling block(s)");

        for (var i = _pendingMobs.Count - 1; i >= 0; i--)
        {
            var mob = _pendingMobs[i];
            var type = mob.Type == null ? null : EntityRegistry.TryGet(mob.Type);
            if (type == null || !KnowsKind(type.Name) || mob.Position is not { Length: 3 } p)
            {
                (dropped ??= []).Add($"mob '{mob.Type ?? "?"}'");
                _pendingMobs.RemoveAt(i);
                continue;
            }

            var center = new Vector3(p[0], p[1], p[2]);
            // A dummy needs no loaded ground to stand on, and must never be lost to the timeout: it is set up at once
            if (!IsCellLoaded(center) && !type.Fixture)
                continue;
            // A tamed animal set aside (Park) comes back only over loaded ground with a player near
            if (mob.Tame != null && (!IsCellLoaded(center - new Vector3(0f, 3f, 0f)) || !PlayerNear(center)))
                continue;

            // A forced spawn, bounded by the hard cap rather than the natural one: a save only holds
            // mobs that lived together (splits may have taken them past the natural cap) plus entries
            // still pending, so restoring up to the hard cap reproduces the saved world, and the ring
            // spawners stay refused until the population falls under the natural cap again. At a full
            // hard cap the entry waits like an unloaded chunk: it stays pending (and is re-saved by
            // CaptureEntities) instead of overfilling the cap-sized healthbar buffers.
            if (RestoreMob(type.Name, center, mob) != null)
                _pendingMobs.RemoveAt(i);
        }

        for (var i = _pendingDrops.Count - 1; i >= 0; i--)
        {
            var drop = _pendingDrops[i];
            if (!SaveNames.TryResolve(drop.Item, out var id) || drop.Position is not { Length: 3 } p)
            {
                (dropped ??= []).Add($"drop '{drop.Item ?? "?"}'");
                _pendingDrops.RemoveAt(i);
                continue;
            }

            var position = new Vector3(p[0], p[1], p[2]);
            if (!IsCellLoaded(position))
                continue;

            var restored = drop.Stuck is { Length: 3 }
                ? _dropManager.SpawnRestoredStuck(id, position, ToVector(drop.Stuck), inBody: false,
                    drop.Age ?? 0f, drop.PickupDelay)
                : _dropManager.SpawnRestored(id, position, ToVector(drop.Velocity), drop.Age ?? 0f,
                    drop.Instance == null ? null : InventorySaveCodec.ImportInstance(0, drop.Instance, new List<string>()),
                    drop.PickupDelay, drop.Count ?? 1, drop.LaidDown ?? false);
            if (!restored)
                (dropped ??= []).Add($"drop '{drop.Item}'");
            _pendingDrops.RemoveAt(i);
        }

        if (dropped != null)
            Log.Warn($"Entity save: dropped {dropped.Count} unrestorable entr{(dropped.Count == 1 ? "y" : "ies")}: {string.Join(", ", dropped)}");

        if (!(_entityRestoreTimer >= SaveConfig.EntityRestoreTimeoutSeconds)
            || (_pendingMobs.Count <= 0 && _pendingDrops.Count <= 0)) return;

        // A tamed animal is never discarded: it waits for its owner's return however long that takes
        var discardedDrops = _pendingDrops.RemoveAll(drop => drop.Instance == null);
        var discardedMobs = _pendingMobs.FindAll(mob => mob.Tame == null);
        if (discardedMobs.Count == 0 && discardedDrops == 0) return;
        Log.Warn($"Entity save: discarded {discardedMobs.Count} mob(s), {discardedDrops} drop(s) whose chunks never loaded or that a full cap kept out");
        foreach (var mob in discardedMobs)
            if (TowerFloorOf(mob) is { } floor)
                _discardedTowerSkeletons.Add(OwedSkeleton.At(floor, SavedBodyCenter(mob)));
        _pendingMobs.RemoveAll(mob => mob.Tame == null);
    }

    /// <summary>How many saved skeletons bound to <paramref name="floor"/> still wait for a restore; they count
    /// as alive toward the floor's lock.</summary>
    internal int PendingTowerSkeletons(TowerFloorRef floor)
    {
        var count = 0;
        foreach (var mob in _pendingMobs)
            if (TowerFloorOf(mob) == floor)
                count++;
        return count;
    }

    /// <summary>Appends the tower floors of the saved skeletons a restore timeout discarded to
    /// <paramref name="into"/>, then forgets them: each is owed back to its floor.</summary>
    internal void TakeDiscardedTowerSkeletons(List<OwedSkeleton> into)
    {
        into.AddRange(_discardedTowerSkeletons);
        _discardedTowerSkeletons.Clear();
    }

    /// <summary>Whether a saved Skeleton King bound to tower <paramref name="tower"/> still waits for a restore, so
    /// its tower stays awake rather than freeing the ritual.</summary>
    internal bool PendingKingFor((int CellX, int CellZ) tower)
    {
        foreach (var mob in _pendingMobs)
            if (mob.Type != null && SkeletonKingManager.HeightOf(mob.Type) > 0f
                && mob.TowerCell is { Length: 2 } cell && cell[0] == tower.CellX && cell[1] == tower.CellZ)
                return true;
        return false;
    }

    /// <summary>Sets a tamed animal that left every player's play aside, whole, as a pending saved entry: it is saved with
    /// the world and comes back once a player is near it again (<see cref="RestorePendingEntities"/>), never discarded.</summary>
    internal void Park(Animal animal) => _pendingMobs.Add(CaptureAnimal(animal));

    // An animal's save data; a mount out over the open void is saved where its ride began (Rides.SavedCenter)
    private EntitySaveData.MobData CaptureAnimal(Animal animal)
    {
        var data = MobSaveCodec.Capture(animal, null);
        var at = _world.Rides.SavedCenter(animal);
        data.Position = [at.X, at.Y, at.Z];
        return data;
    }

    /// <summary>Brings every tamed animal set aside that the player keyed <paramref name="key"/> owns back into the world at
    /// <paramref name="at"/> at once, each with where it was set aside. One the hard mob cap keeps out goes on waiting.
    /// <paramref name="companionsOnly"/> leaves out those told to stay and the kinds that are no companions
    /// (<see cref="TameSpec.Companion"/>).</summary>
    internal List<(Animal Animal, Vector3 Was)> RecallParked(string key, Vector3 at, bool companionsOnly = false)
    {
        var recalled = new List<(Animal, Vector3)>();
        for (var i = _pendingMobs.Count - 1; i >= 0; i--)
        {
            var mob = _pendingMobs[i];
            if (mob.Tame is not { } tame || mob.Type is not { } name || mob.Position is not { Length: 3 }
                || !TameBond.Owns(tame.Owner ?? "", key) || EntityRegistry.TryGet(name) is not { } type || !KnowsKind(name)
                || companionsOnly && (tame.Stay || type.Tame is not { Companion: true })
                || RestoreMob(name, at, mob) is not Animal animal) continue;
            _pendingMobs.RemoveAt(i);
            recalled.Add((animal, SavedBodyCenter(mob)));
        }
        return recalled;
    }

    // Spawns a saved mob at a point with the health, facing, motion, danger and bond it was saved with; null at a full
    // hard cap
    private Mob? RestoreMob(string kind, Vector3 center, EntitySaveData.MobData mob)
    {
        var spawned = SpawnSaved(kind, center, mob);
        if (spawned == null) return null;
        // Its danger first, so the health it comes back with is clamped to its own pool
        if (mob.Danger is { } danger)
        {
            var (tier, champion, trait) = RegionDanger.Unpack((byte)danger);
            spawned.SetDanger(tier, champion, trait);
        }
        spawned.RestoreState(mob.Health ?? spawned.MaxHealth, mob.Facing ?? 0f, ToVector(mob.Velocity));
        if (mob.Tame is { } tame && spawned is Animal animal)
        {
            var lost = new List<string>();
            animal.RestoreBond(tame.Owner ?? "", tame.SaddleCount(), tame.Stay,
                tame.Chests is { } chests ? ChestSaveCodec.Import(chests, lost) : null);
            if (lost.Count > 0) Log.Warn($"A mount's chests held content that no longer exists: {string.Join(", ", lost)}");
        }
        if (mob.Milk is { } milk) (spawned as Animal)?.Milk?.Restore(milk);
        if (mob.Habit is { } habit) (spawned as Animal)?.RestoreHabit(habit);
        if (mob.Dps is { } dps && spawned is TrainingDummy dummy) dummy.Meter.Hold(dps);
        return spawned;
    }

    // Whether a player the mobs see stands within the parked animals' return distance of a point
    private bool PlayerNear(Vector3 at)
    {
        var targets = _world.Director.RefreshTargets();
        for (var i = 0; i < targets.Count; i++)
        {
            var eye = targets[i].Eye;
            var dx = eye.X - at.X;
            var dz = eye.Z - at.Z;
            if (dx * dx + dz * dz <= TamingConfig.ParkedReturnBlocks * TamingConfig.ParkedReturnBlocks) return true;
        }
        return false;
    }

    // A saved mob's body center
    private static Vector3 SavedBodyCenter(EntitySaveData.MobData mob) =>
        mob.Position is { Length: 3 } p ? new Vector3(p[0], p[1], p[2]) : Vector3.Zero;

    // The tower floor a saved skeleton counts toward, or null for an untagged or other entry
    private static TowerFloorRef? TowerFloorOf(EntitySaveData.MobData mob) =>
        mob.TowerCell is { Length: 2 } cell && mob.TowerFloor is >= 0 and var floor
        && mob.Type != null && SkeletonManager.HeightOf(mob.Type) > 0f
            ? new TowerFloorRef(cell[0], cell[1], floor)
            : null;

    // Whether the chunk owning the cell under a world position is loaded
    private bool IsCellLoaded(Vector3 position) =>
        _chunkManager.ChunkAt(MathUtils.FloorToInt(position.X), MathUtils.FloorToInt(position.Y),
            MathUtils.FloorToInt(position.Z)) != null;

    // A saved float[3] as a vector; anything else is zero
    private static Vector3 ToVector(float[]? v) => v is { Length: 3 } ? new Vector3(v[0], v[1], v[2]) : Vector3.Zero;

    /// <summary>
    /// One autosave pass: snapshots up to <see cref="SaveConfig.MaxAutosaveSnapshotsPerCall"/>
    /// modified loaded chunks to the save store (the copies are cheap; encoding and disk I/O run
    /// on its writer thread), then the player and the entities. A burst
    /// that fills the cap leaves the timer due, so the rest continues next frame instead of
    /// stalling this one.
    /// </summary>
    private void Autosave()
    {
        var snapshots = _chunkManager.FlushModified(SaveConfig.MaxAutosaveSnapshotsPerCall);
        if (snapshots >= SaveConfig.MaxAutosaveSnapshotsPerCall)
        {
            _autosaveTimer = SaveConfig.AutosaveIntervalSeconds;
            return;
        }

        _autosaveTimer = 0;
        SaveWoodDamageIfChanged();
        SaveMapIfChanged(wait: false);
        SavePlayerState();
        SaveEntityState();
        SaveStationState();
    }

    /// <summary>
    /// The player as <see cref="PlayerSaveCodec"/> writes it. While still Loading the saved clock
    /// has not been applied yet, so a flush then keeps the saved one instead of overwriting it
    /// with an unrestored clock. No position is written before the spawn settled: until
    /// <c>UpdateArrival</c> has placed the player, <see cref="Camera.Position"/> is the
    /// pre-settle hold eye, and saving it would make <c>ApplySavedPlayer</c> mark the spawn settled
    /// on the next load and skip the surface search. A close mid-load therefore persists everything
    /// but the pose, and the next load searches again.
    /// </summary>
    private PlayerSaveData CapturePlayer()
    {
        if (_serverMode)
            return CaptureHostedPlayer();

        // A rider is saved standing beside its mount: the ride itself is not saved
        var pos = _world.Rides.StandingEye();
        return new PlayerSaveData
        {
            Position = LocalPlayer.SpawnSettled ? [pos.X, pos.Y, pos.Z] : null,
            Yaw = Camera.Yaw,
            Pitch = Camera.Pitch,
            Creative = Camera.IsCreative,
            Flying = Camera.IsFlying,
            Health = _health.Health,
            Mana = _health.Mana.Current,
            LightingClock = Phase == WorldPhase.Loading ? _savedPlayer?.LightingClock ?? LightingTime : LightingTime,
            RespawnEye = LocalPlayer.HasRespawnEye ? [LocalPlayer.RespawnEye.X, LocalPlayer.RespawnEye.Y, LocalPlayer.RespawnEye.Z] : null,
            Inventory = Inventory.Export(),
            Quests = LocalPlayer.CaptureQuests(),
            Arcana = Inventory.Arcana.Export()
        };
    }

    /// <summary>
    /// The player a server writes: never its own camera (forced creative and flying, parked at
    /// the players' centroid), but the player.json the world was opened with, with only the
    /// lighting clock refreshed. Its inventory too is written back as it was opened: every
    /// connected player carries their own (saved under <see cref="WorldStore.PlayersDirectoryName"/>),
    /// so nothing a client picks up or spends reaches the singleplayer owner's file. A world that
    /// had none gets no pose, no creative or flight, no respawn eye and no inventory, so opening it
    /// in singleplayer later searches the surface for a survival spawn as a new world would.
    /// </summary>
    private PlayerSaveData CaptureHostedPlayer() =>
        new()
        {
            Position = _hostedPlayer?.Position,
            Yaw = _hostedPlayer?.Yaw,
            Pitch = _hostedPlayer?.Pitch,
            Creative = _hostedPlayer?.Creative ?? false,
            Flying = _hostedPlayer?.Flying ?? false,
            Health = _hostedPlayer?.Health ?? _health.Health,
            Mana = _hostedPlayer?.Mana ?? _health.Mana.Current,
            // Like a game world: until the flip has applied the saved clock, keep the saved one
            LightingClock = Phase == WorldPhase.Loading ? _hostedPlayer?.LightingClock ?? LightingTime : LightingTime,
            RespawnEye = _hostedPlayer?.RespawnEye,
            Inventory = _hostedPlayer?.Inventory,
            Quests = _hostedPlayer?.Quests,
            Arcana = _hostedPlayer?.Arcana
        };

    /// <summary>Enqueues <see cref="PlayerSaveCodec.FileName"/>; does nothing without a save store.</summary>
    private void SavePlayerState()
    {
        _saveStore?.EnqueueFile(PlayerSaveCodec.FileName, PlayerSaveCodec.ToBytes(CapturePlayer()));
    }

    // Whether a saved mob of the named kind can come back: its kind is one this world runs
    private bool KnowsKind(string name) =>
        (_slimes != null && string.Equals(name, "slime", StringComparison.OrdinalIgnoreCase))
        || (_goblins != null && (string.Equals(name, "goblin", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(name, Goblin.ChieftainEntityName, StringComparison.OrdinalIgnoreCase)))
        || (_hellMobs != null && HellMobManager.HeightOf(name) > 0f)
        || (_skyMobs != null && SkyMobManager.HeightOf(name) > 0f)
        || (_wildlife != null && WildlifeSpecies.HeightOf(name) > 0f)
        || (_caveMobs != null && CaveMobManager.HeightOf(name) > 0f)
        || GardenMobManager.HeightOf(name) > 0f
        || (_skeletons != null && SkeletonManager.HeightOf(name) > 0f)
        || (_kings != null && SkeletonKingManager.HeightOf(name) > 0f)
        || (_sandworms != null && string.Equals(name, Sandworm.EntityName, StringComparison.OrdinalIgnoreCase))
        || _world.Dummies.Knows(name);

    // A forced spawn of a saved mob of a known kind (null at a full hard cap); a hell mob's layer and a sky
    // mob's zone tier, and so its pool, follow from its saved position, while a cave mob's depth tier is saved
    // (a cave mob saved without one takes the depth tier of its saved position)
    private Mob? SpawnSaved(string name, Vector3 center, EntitySaveData.MobData mob)
    {
        // Before the skeleton and hell fall-throughs: a Skeleton King comes back bound to its tower (its home and leash
        // follow from the site), with no ritual and no rise; the restored health then sets the
        // brain's phase silently on its first observation, so a reload never re-summons
        if (SkeletonKingManager.HeightOf(name) > 0f)
        {
            var home = mob.TowerCell is { Length: 2 } c && TowerPlacement.TryGetSite(c[0], c[1], out var site)
                ? _world.Landmarks.Towers.Track(site).KingHome
                : SkeletonKingHome.Unbound(center - new Vector3(0f, MobConfig.SkeletonKingHeight / 2f, 0f));
            return _kings!.Spawn(center, home, spawnIn: false);
        }
        if (_world.Dummies.Knows(name))
            return _world.Dummies.Spawn(center, mob.Facing ?? 0f, spawnIn: false);
        // A file saved before slimes had sizes carries none: those were all the smallest size
        if (string.Equals(name, "slime", StringComparison.OrdinalIgnoreCase))
            return _slimes!.Spawn(center, mob.Size ?? SlimeSize.Min);
        if (string.Equals(name, "goblin", StringComparison.OrdinalIgnoreCase))
            return _goblins!.Spawn(center, mob.Ammo ?? 0, mob.Torches ?? 0);
        if (string.Equals(name, Goblin.ChieftainEntityName, StringComparison.OrdinalIgnoreCase))
            return _goblins!.SpawnChieftain(center, spawnIn: false);
        if (SkyMobManager.HeightOf(name) > 0f)
        {
            // Its tier from where it spawned; a mob saved before sky mobs kept one reads it where it stands
            var sky = _skyMobs!.Spawn(name, center);
            if (mob.Tier is { } tier) sky?.RestoreTier(tier);
            return sky;
        }
        if (WildlifeSpecies.HeightOf(name) > 0f)
            return _wildlife!.Spawn(name, center, spawnIn: false);
        // Before the hell fall-through, which would otherwise take the skeleton
        if (SkeletonManager.HeightOf(name) > 0f)
        {
            var skeleton = _skeletons!.Spawn(center, Skeleton.RoleOf(name),
                SkeletonOutfit.FromCode(mob.Outfit ?? 0));
            if (skeleton != null) skeleton.Floor = TowerFloorOf(mob);
            return skeleton;
        }
        if (string.Equals(name, Sandworm.EntityName, StringComparison.OrdinalIgnoreCase))
        {
            // A restored worm resumes the hunt under the sand at once, without a second thump
            var worm = _sandworms!.Spawn(center, mob.Facing ?? 0f);
            worm?.Brain.SkipThump();
            return worm;
        }
        // Before the hell fall-through, which would otherwise take the cave mob
        if (CaveMobManager.HeightOf(name) > 0f)
        {
            var cave = _caveMobs!.Spawn(name, center, mob.Tier ?? CaveDifficulty.TierAt(center.Y));
            if (cave is not Mummy mummy) return cave;
            // A mummy that rose by day keeps what was left of its leave in the sun, one of a pyramid's its harder blows
            if (mob.DayLeave is { } leave) mummy.KeepOutFor(leave);
            if (PyramidPlacement.TryFindHolding(center, out _)) mummy.GuardPyramid();
            return cave;
        }
        // Likewise a Lost Garden mob, hidden, rooted and at the height it was
        if (GardenMobManager.HeightOf(name) > 0f)
            return _world.Populations.GardenMobs.Place(name, center, MobSaveCodec.GardenStateOf(mob.Garden), spawnIn: false);
        return _hellMobs!.Spawn(name, center);
    }

    /// <summary>
    /// The live mobs and drops as <see cref="EntitySaveCodec"/> writes them: every living slime,
    /// goblin, hell, sky, cave and garden mob, skeleton, Skeleton King (not one fading out) and sandworm (kind by <see cref="EntityType.Name"/>, body center, health,
    /// facing, velocity, a goblin's ammo and torches, a slime's size, a cave or sky mob's tier, a king's tower) and the item drops nearest the player first, capped at
    /// <see cref="SaveConfig.MaxSavedDrops"/>, by <see cref="SaveNames"/> name (an id
    /// with no name is skipped with one warning). Entries still pending a restore are appended, so a
    /// flush during loading, or before a far entity's chunk arrived, never loses them.
    /// </summary>
    private EntitySaveData CaptureEntities()
    {
        var slimes = Slimes;
        var mobs = (from t in slimes where !t.IsDead select MobSaveCodec.Capture(t, null, t.Size)).ToList();
        var goblins = Goblins;
        // A sleeper, asleep or woken, is not saved: its bedroll still holds it until it dies and lays it down again
        // (DungeonSleepers)
        mobs.AddRange(from t in goblins where !t.IsDead && !t.IsSleeper
            select MobSaveCodec.Capture(t, t.Ammo, torches: t.Torches));
        mobs.AddRange(from t in HellMobs where !t.IsDead select MobSaveCodec.Capture(t, null));
        mobs.AddRange(from t in SkyMobs where !t.IsDead select MobSaveCodec.Capture(t, null, tier: t.Tier));
        // The scarabs a sandworm called are its brood of the moment: the restored worm calls new ones,
        // and a nest's wasps are its own: it lets them out again (WaspNests)
        mobs.AddRange(from t in _world.Populations.Wildlife where !t.IsDead && t is not (GiantScarab { IsSummoned: true } or GiantWasp { Home: not null })
            select CaptureAnimal(t));
        // A pharaoh is not saved: its pyramid raises it fresh on its throne when a player comes back
        mobs.AddRange(from t in CaveMobs where !t.IsDead && t is not Pharaoh
            select MobSaveCodec.Capture(t, null, tier: t.Tier));
        // A running fight is not saved, so its mobs are not either, nor a boss's; unfinished rooms are guarded anew
        mobs.AddRange(from t in _world.Populations.GardenMobs.Mobs where !t.IsDead && !t.IsDying && _world.Landmarks.Gardens.Fights?.Owns(t) != true
                && _world.Landmarks.Gardens.Garrisons?.Owns(t) != true && _world.Populations.GardenBossManager?.Owns(t) != true
            select MobSaveCodec.Capture(t, null));
        mobs.AddRange(from t in Skeletons where !t.IsDead
            select MobSaveCodec.Capture(t, null, floor: t.Floor, outfit: t.Outfit.Code));
        // A fading king is not saved: a reload never brings back a king its tower already let go
        mobs.AddRange(from t in SkeletonKings where !t.IsDead && !t.IsDying
            select MobSaveCodec.Capture(t, null, tower: t.Home.Tower));
        mobs.AddRange(from t in Sandworms where !t.IsDead select MobSaveCodec.Capture(t, null));
        mobs.AddRange(from t in _world.Dummies.All select MobSaveCodec.Capture(t, null));
        mobs.AddRange(_pendingMobs);

        _dropSort.Clear();
        var eye = Camera.Position;
        var liveDrops = _dropManager.Drops;
        foreach (var itemDrop in liveDrops)
            _dropSort.Add((Vector3.DistanceSquared(itemDrop.Position, eye), itemDrop));

        _dropSort.Sort(static (a, b) => a.dist2.CompareTo(b.dist2));

        var drops = new List<EntitySaveData.DropData>();
        var unnamed = 0;
        for (var i = 0; i < _dropSort.Count; i++)
        {
            var drop = _dropSort[i].drop;
            if (drops.Count >= SaveConfig.MaxSavedDrops && drop.Instance == null) continue;
            if (SaveNames.NameOf(drop.BlockId) is not { } name)
            {
                unnamed++;
                continue;
            }

            drops.Add(new EntitySaveData.DropData
            {
                Item = name,
                Position = [drop.Position.X, drop.Position.Y, drop.Position.Z],
                Velocity = [drop.Velocity.X, drop.Velocity.Y, drop.Velocity.Z],
                Instance = drop.Instance == null ? null : InventorySaveCodec.ExportInstance(drop.Instance, new List<string>()),
                Age = drop.Age,
                PickupDelay = drop.PickupDelay,
                Count = drop.Count > 1 ? drop.Count : null,
                LaidDown = drop.LaidDown ? true : null,
                Stuck = drop.Stick == DropStick.Terrain ? [drop.StuckHeading.X, drop.StuckHeading.Y, drop.StuckHeading.Z] : null
            });
        }
        _dropSort.Clear();
        for (var i = 0; i < _pendingDrops.Count; i++)
            if (drops.Count < SaveConfig.MaxSavedDrops || _pendingDrops[i].Instance != null) drops.Add(_pendingDrops[i]);

        if (unnamed > 0)
            Log.Warn($"Entity save: skipped {unnamed} drop(s) of an item with no save name");
        var data = new EntitySaveData
        {
            Mobs = mobs, Drops = drops, BoarKills = _wildlife is { DireBoars.Kills: > 0 and var kills } ? kills : null,
            DinosaurKills = _wildlife is { TRexes.Kills: > 0 and var dinosaurs } ? dinosaurs : null,
        };
        _inFlight.Capture(data);
        return data;
    }

    /// <summary>Enqueues <see cref="EntitySaveCodec.FileName"/>; does nothing without a save store.</summary>
    private void SaveEntityState()
    {
        _saveStore?.EnqueueFile(EntitySaveCodec.FileName, EntitySaveCodec.ToBytes(CaptureEntities()));
    }

    /// <summary>
    /// Fills the (empty) station registries from <c>stations.json</c>. No wait for chunks is needed:
    /// each manager freezes a cell in an unloaded chunk and, once the chunk is there, its own update
    /// sweeps an entry whose block is gone (dropping what it held), so a stale entry never lives on.
    /// One warning covers every invalid entry or name that no longer resolves.
    /// </summary>
    private void RestoreStations(StationSaveData? saved, ChunkSaveStore? saveStore)
    {
        if (saved == null)
            return;
        GardenDealUpgrade.Apply(saved, saveStore?.IndexedChunks ?? []);
        var skipped = _world.Stations.Lanterns.Restore(saved.Lanterns) + _campfires.Restore(saved.Campfires) + _querns.Restore(saved.Querns)
            + _world.Stations.Machines.Restore(saved.Machines) + _world.Stations.Machines.RestorePicks(saved.MachinePicks)
            + _world.Stations.Machines.Ports.Restore(saved.SideRoles)
            + _world.Stations.Pipes.Ports.Restore(saved.PipeRoles) + _world.Stations.FluidPipes.Ports.Restore(saved.FluidPipeRoles)
            + _kilns.Restore(saved.Kilns) + _casting.Restore(saved.Casts) + _world.Stations.Chests.Restore(saved.Chests)
            + _world.Waystones.Registry.Restore(saved.Waystones) + _world.Stations.Smithing.Restore(saved)
            + _world.Landmarks.Towers.Restore(saved.Towers) + _world.Stations.Stumps.Restore(saved.Stumps) + _world.Stations.IngotPiles.Restore(saved.IngotPiles)
            + _world.Stations.Signs.Restore(saved.Signs) + _world.Stations.StationTools.Restore(saved.StationTools)
            + _world.Stations.StandingCrucibles.Restore(saved.StandingCrucibles) + _world.Trees.Saplings.Restore(saved.Saplings)
            + _world.Stations.Works.Restore(saved.ArcanaWorks) + _world.Landmarks.Pyramids.Restore(saved.Pyramids)
            + _world.Landmarks.Shrines.Restore(saved.JungleShrines)
            + _world.Landmarks.Gardens.Restore(saved.Gardens) + _world.Landmarks.Statues.Restore(saved.GardenStatues)
            + _world.Landmarks.Puzzles.Restore(saved.GardenPuzzles)
            + _world.Stations.CharcoalPiles.Restore(saved.CharcoalPiles) + _world.Stations.Taps.Restore(saved.TapHoles)
            + _world.Stations.Sites.Restore(saved.BuildingSites)
            + Simulation.Fire.FireSaves.Restore(_world.Fires, saved.BlockFires);
        _world.Fires.SpreadEnabled = !saved.FireSpreadOff;
        _world.Landmarks.Dens?.Restore(saved.Dens);
        _world.Landmarks.Igloos?.Restore(saved.Igloos);
        _world.Landmarks.WaspNests?.Restore(saved.WaspNests);
        _world.Landmarks.EntGrove?.Restore(saved.Ents);
        _world.TempWebs.Restore(saved.TempWebs);
        skipped += RailSaves.Restore(saved.Railway, _world.Railway.Graph, _world.Railway.Carts, _world.Railway.Generated);
        skipped += ElectricSaves.Restore(saved.Electricity, _world.Electricity.Graph, _world.Electricity.Batteries);
        _world.Electricity.JudgeAll();
        if (skipped > 0)
            Log.Warn($"Station save: dropped {skipped} invalid or unresolvable saved station entr{(skipped == 1 ? "y" : "ies")}");
    }

    /// <summary>Enqueues <see cref="StationSaveCodec.FileName"/>; does nothing without a save store.</summary>
    private void SaveStationState()
    {
        if (_saveStore == null) return;
        // A king killed earlier this frame defeats its tower before the altar is captured, never saved as dormant
        _world.Landmarks.Towers.SettleAltars(_kings, PendingKingFor);
        var data = new StationSaveData
        {
            Campfires = _campfires.Capture(),
            Querns = _querns.Capture(),
            Machines = _world.Stations.Machines.Capture(),
            MachinePicks = _world.Stations.Machines.CapturePicks(),
            SideRoles = _world.Stations.Machines.Ports.Capture(),
            PipeRoles = _world.Stations.Pipes.Ports.Capture(),
            FluidPipeRoles = _world.Stations.FluidPipes.Ports.Capture(),
            Kilns = _kilns.Capture(),
            Casts = _casting.Capture(),
            Chests = _world.Stations.Chests.Capture(),
            Lanterns = _world.Stations.Lanterns.Capture(),
            Stumps = _world.Stations.Stumps.Capture(),
            BuildingSites = _world.Stations.Sites.Capture(),
            TapHoles = _world.Stations.Taps.Capture(),
            IngotPiles = _world.Stations.IngotPiles.Capture(),
            Signs = _world.Stations.Signs.Capture(),
            StationTools = _world.Stations.StationTools.Capture(),
            StandingCrucibles = _world.Stations.StandingCrucibles.Capture(),
            Waystones = _world.Waystones.Registry.Capture(),
            Towers = _world.Landmarks.Towers.Capture(),
            Saplings = _world.Trees.Saplings.Capture(),
            Dens = _world.Landmarks.Dens?.Capture(),
            Igloos = _world.Landmarks.Igloos?.Capture(),
            WaspNests = _world.Landmarks.WaspNests?.Capture(_world.Clock.LightingTime),
            Ents = _world.Landmarks.EntGrove?.Capture(),
            TempWebs = _world.TempWebs.Capture(),
            ArcanaWorks = _world.Stations.Works.Capture(),
            Pyramids = _world.Landmarks.Pyramids.Capture(),
            JungleShrines = _world.Landmarks.Shrines.Capture(),
            Gardens = _world.Landmarks.Gardens.Capture(),
            GardenDeal = GardenDealUpgrade.Version,
            GardenStatues = _world.Landmarks.Statues.Capture(),
            GardenPuzzles = _world.Landmarks.Puzzles.Save(),
            CharcoalPiles = _world.Stations.CharcoalPiles.Capture(),
            Railway = RailSaves.Capture(_world.Railway.Graph, _world.Railway.Carts, _world.Railway.Generated),
            Electricity = ElectricSaves.Capture(_world.Electricity.Graph, _world.Electricity.Batteries),
            BlockFires = Simulation.Fire.FireSaves.Capture(_world.Fires),
            FireSpreadOff = !_world.Fires.SpreadEnabled,
        };
        _world.Stations.Smithing.Capture(data);
        _saveStore.EnqueueFile(StationSaveCodec.FileName, StationSaveCodec.ToBytes(data));
    }

    /// <summary>Enqueues <see cref="WoodDamageCodec.FileName"/> when the chop damage changed since the last
    /// write; does nothing without a save store.</summary>
    private void SaveWoodDamageIfChanged()
    {
        var damage = _chunkManager.ChopDamage;
        var version = damage.Version;
        if (_saveStore == null || version == _woodDamageVersionSaved)
            return;
        _saveStore.EnqueueFile(WoodDamageCodec.FileName, WoodDamageCodec.ToBytes(damage.Export()));
        _woodDamageVersionSaved = version;
    }

    /// <summary>
    /// Enqueues <see cref="MapSaveCodec.FileName"/> when the explored map changed since the last write; does nothing
    /// without a save store or before the HUD built the map. The tiles are listed here, on the main thread, and encoded
    /// (a few MB deflated) on a pool thread during play, one encode at a time, so an autosave never hitches;
    /// <paramref name="wait"/> (the closing flush) first waits for one in flight, then encodes inline, so the last write
    /// queued is always the newest map.
    /// </summary>
    private void SaveMapIfChanged(bool wait)
    {
        if (_saveStore is not { } store || _world.Renderer.Map is not { } map)
            return;
        if (_mapSave is { IsCompleted: false })
        {
            if (!wait) return;
            _mapSave.Wait();
        }
        if (map.ExploredVersion == _mapVersionSaved)
            return;
        var tiles = map.ExportExplored();
        _mapVersionSaved = map.ExploredVersion;
        if (wait)
            store.EnqueueFile(MapSaveCodec.FileName, MapSaveCodec.ToBytes(tiles));
        else
            _mapSave = Task.Run(() => store.EnqueueFile(MapSaveCodec.FileName, MapSaveCodec.ToBytes(tiles)));
    }

    /// <summary>
    /// Hands every modified loaded chunk, the player
    /// (<see cref="PlayerSaveCodec.FileName"/>) and the mobs and drops
    /// (<see cref="EntitySaveCodec.FileName"/>) to the save store, so what the player sees now is
    /// what the save holds once the writer drains. Main thread only; no GL, no profiler span and no
    /// shutdown. <see cref="World.SaveAndDispose"/> is the caller that closes the world: it stops and
    /// joins the generation and LOD workers and drains the mesh runners
    /// (<see cref="ChunkManager.DrainMeshWork"/>) first, so this flush sees a quiescent world, then
    /// calls this, then <see cref="ChunkSaveStore.Shutdown"/> with
    /// <see cref="SaveConfig.SaveWriterShutdownTimeoutSeconds"/>, releases the geometry
    /// and finally <see cref="WorldSeed.EndWorld"/>. A server whose last player left calls it too
    /// (<see cref="Networking.ServerSide.GameServer.UpdateWorld"/>), with the world still live. Does nothing without a save store.
    /// </summary>
    internal void FlushAll()
    {
        _waypoints?.SaveIfChanged();
        if (_saveStore == null)
        {
            // A connected client keeps only its explored map and its waypoints, in its own cache
            SaveClientMapIfChanged(wait: true);
            return;
        }
        _chunkManager.FlushModified(int.MaxValue);
        SaveWoodDamageIfChanged();
        SaveMapIfChanged(wait: true);
        SavePlayerState();
        SaveEntityState();
        SaveStationState();
        _autosaveTimer = 0;
    }
}
