using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Glide;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Networking.Client;

/// <summary>
/// The multiplayer client's mirror of its server: applies the server's cell changes, its entity
/// snapshots (mobs and drops, plus the primed TNT and falling cubes it mirrors for display only),
/// its station snapshots and the player's health, and keeps the remote player set in step with the
/// player list. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class ClientMirror
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly DropManager _dropManager;
    private readonly TntManager _tntManager;
    private readonly FallingBlockManager _falling;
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
    private readonly CampfireManager _campfires;
    private readonly QuernManager _querns;
    private readonly KilnManager _kilns;
    private readonly CastingManager _casting;
    private readonly BlockDebrisSystem _debris;
    private readonly PlayerHealth _health;
    private readonly List<RemotePlayer> _remotePlayers;
    private readonly bool _clientMode;
    private readonly bool _serverMode;

    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private AmbientEffects Ambient => _world.Ambient;
    private MobStrikes Strikes => _world.Strikes;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;

    internal ClientMirror(World world, ChunkManager chunkManager, DropManager dropManager, TntManager tntManager,
        FallingBlockManager falling, SlimeManager? slimes, GoblinManager? goblins, HellMobManager? hellMobs,
        SkyMobManager? skyMobs, WildlifeManager? wildlife, CaveMobManager? caveMobs, SkeletonManager? skeletons, SkeletonKingManager? kings, SandwormManager? sandworms,
        GardenBossManager? gardenBosses,
        CampfireManager campfires, QuernManager querns, KilnManager kilns, CastingManager casting,
        BlockDebrisSystem debris, PlayerHealth health, List<RemotePlayer> remotePlayers, bool clientMode,
        bool serverMode)
    {
        _world = world;
        _chunkManager = chunkManager;
        _dropManager = dropManager;
        _tntManager = tntManager;
        _falling = falling;
        _slimes = slimes;
        _goblins = goblins;
        _hellMobs = hellMobs;
        _skyMobs = skyMobs;
        _wildlife = wildlife;
        _caveMobs = caveMobs;
        _skeletons = skeletons;
        _kings = kings;
        _sandworms = sandworms;
        _gardenBosses = gardenBosses;
        _campfires = campfires;
        _querns = querns;
        _kilns = kilns;
        _casting = casting;
        _debris = debris;
        _health = health;
        _remotePlayers = remotePlayers;
        _clientMode = clientMode;
        _serverMode = serverMode;
    }

    private readonly HashSet<int> _remoteIdsSeen = [];

    /// <summary>What the other players' characters look like.</summary>
    internal PlayerLookMirror Looks { get; } = new();

    // Multiplayer client: server-authoritative mobs by network id, and the reconcile scratch.
    private readonly Dictionary<int, Mob> _netMobs = [];
    private readonly HashSet<int> _netMobsSeen = [];
    private readonly List<int> _netMobRemovals = [];
    private readonly HashSet<Vector3> _netTouchedChunks = [];
    // Multiplayer client: a block-change batch's writes, and the chunks they remesh and relight (ChunkCellCache.Write)
    private readonly ChunkCellCache _netCells = new();
    // Multiplayer client: the cells of a block-change batch that are lava hardening, for the steam
    private readonly List<Vector3> _netHardened = [];

    // Multiplayer client: the server's primed TNT by network id (display-only mirrors, so a cube
    // keeps its strobe clock across snapshots), its reconcile scratch, and the falling cubes of the
    // newest snapshot, rebuilt wholesale.
    private readonly Dictionary<int, PrimedTnt> _netTnt = [];
    // The mirrored drops by network id, kept across snapshots so each keeps its spin and glides
    private readonly Dictionary<int, ItemDrop> _netDrops = [];
    private readonly HashSet<int> _netDropsSeen = [];
    private readonly List<int> _netDropRemovals = [];
    private readonly HashSet<int> _netTntSeen = [];
    private readonly List<int> _netTntRemovals = [];
    private readonly List<(Vector3 Center, ushort BlockId)> _netFalling = [];
    // The mirrored falling cubes by network id, kept across snapshots so each glides on between them
    private readonly Dictionary<int, FallingBlock> _netFallingCubes = [];
    private readonly HashSet<int> _netFallingSeen = [];
    private readonly List<int> _netFallingRemovals = [];

    // Multiplayer client: the server's projectiles by network id, flown on locally between snapshots, and their draw list
    private readonly Dictionary<int, ThrownProjectile> _netProjectiles = [];
    private readonly HashSet<int> _netProjectilesSeen = [];
    private readonly List<int> _netProjectileRemovals = [];
    private readonly List<ThrownProjectile> _netProjectileList = [];

    /// <summary>The server's projectiles in flight (every mob's missiles and the other players' throws), mirrored from its
    /// snapshots; drawn with the client's own throws.</summary>
    internal IReadOnlyList<ThrownProjectile> Projectiles => _netProjectileList;

    /// <summary>This client's own player id on the server, as the last entity snapshot named it (0 before one).</summary>
    internal int SelfId { get; private set; }

    /// <summary>This client's reel minigame bar as the server last sent it, null while none is up.</summary>
    internal FishingBarState? FishingBar { get; set; }

    /// <summary>The server's fishing lures, every player's own included.</summary>
    internal LureMirror Lures { get; } = new();
    private readonly List<(Vector3 Center, ushort BlockId)> _netFallingPrevious = [];

    /// <summary>
    /// The server's damage of mined blocks (<see cref="NetMessage.BlockDamage"/>): stored (a damage of 0
    /// clears the cell) so the bite or the cracks draw and this client's mining counts on from it, with each chunk
    /// whose trunk cells changed remeshed. Another player's hit on the very block this client is mining is added to its
    /// own count, which already holds hits the server has yet to hear of.
    /// </summary>
    internal void ApplyBlockDamage(IReadOnlyList<BlockDamageCodec.Cell> cells)
    {
        _netTouchedChunks.Clear();
        foreach (var cell in cells)
        {
            var total = cell.Hit > 0f && _world.LeftClick.TryAddSharedHit(new Vector3(cell.X, cell.Y, cell.Z), cell.Hit, out var mine)
                ? mine
                : cell.Damage;
            if (!cell.Wood)
            {
                if (_chunkManager.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && id != 0)
                    _chunkManager.Wear.Set(cell.X, cell.Y, cell.Z, id, total);
                continue;
            }
            if (_chunkManager.ChopDamage.Set(cell.X, cell.Y, cell.Z, total, cell.Face)
                && _chunkManager.ChunkAt(cell.X, cell.Y, cell.Z) is { } chunk)
                _netTouchedChunks.Add(chunk.Position);
        }
        foreach (var pos in _netTouchedChunks)
            _chunkManager.ImmediateRemesh(pos);
    }

    private static bool IsTreeCell(ushort id) => BlockType.IsTreeWood(id) || TreeGenerator.IsLeaf(id);

    /// <summary>
    /// Applies a batch of server cell values (an explosion, a fluid step, a fell, or the correction
    /// answering one of this client's intents) in one pass: raw writes with no per-cell remesh, then
    /// one async rebuild of every chunk the writes touch, each once however many of its cells changed,
    /// plus the light reach of the cells whose swap changes light or shadow (the singleplayer
    /// simulation's rule, <see cref="ChunkCellCache.Write"/>: a remote lamp or roof edit or a lava
    /// front relights the edge and corner chunks too, while settling water or a growing crop rebuilds
    /// only the chunks it is in or borders). A cell that already holds the value is skipped, so a
    /// correction confirming a prediction costs nothing. A quern that arrives registers its block
    /// entity so it draws, whether a player placed a site-locked block is noted for its lock
    /// (<see cref="NetCellChange.Placed"/>), and a defeated tower's falling cells play its collapse show
    /// (<see cref="World.CollapseEffects"/>). Never raises <see cref="World.BlockEdited"/>, so it
    /// cannot loop.
    /// </summary>
    internal void ApplyNetworkBlockChanges(IReadOnlyList<NetCellChange> changes)
    {
        // The broken blocks come apart from the geometry they still have
        if (_clientMode) _world.Crumbles.ShowBroken(changes, _remotePlayers);
        _netCells.BeginFrame(_chunkManager);
        _netHardened.Clear();
        foreach (var change in changes)
        {
            var chunk = _chunkManager.ChunkAt(change.X, change.Y, change.Z);
            if (chunk == null)
                continue;
            var loaded = _chunkManager.TryGetCell(change.X, change.Y, change.Z, out var id, out var state);
            // Before the skip: a cell that already holds the block may still be told whose it is
            if (change.Placed) _chunkManager.MarkPlayerPlaced(change.X, change.Y, change.Z);
            else if (id != change.Id || BlockType.IsSiteLocked(change.Id))
                _chunkManager.UnmarkPlayerPlaced(change.X, change.Y, change.Z);
            if (loaded && id == change.Id && state == change.State)
                continue;
            // A door someone else opened or shut swings here too (before the write, like the local toggle)
            if (id == change.Id && DoorState.IsOpen(state) != DoorState.IsOpen(change.State))
                _world.DoorSwings.Start(change.X, change.Y, change.Z, id, change.State);
            // ...and a bell's new state is a stroke
            if (id == change.Id)
                _world.BellSwings.Start((change.X, change.Y, change.Z), id, change.State);
            _netCells.Write(change.X, change.Y, change.Z, change.Id, change.State, remesh: true);
            // A temporary web starts (or ends) its drawn spread as its cell arrives
            _world.TempWebs.NoteCell(change.X, change.Y, change.Z, change.Id, change.State);
            // A tree cell gone may be a fell whose message comes next: the chunk keeps the standing tree's mesh until
            // that copy can be drawn (FellRemesh), or a short grace when no fell claims it
            if (_clientMode && IsTreeCell(id) && !IsTreeCell(change.Id))
                _world.Edits.FellRemesh.HoldForFell(chunk.Position);
            // The server's falling cube writing itself back: dust as if it fell the client fall, since
            // the mirror never told how far (a client in a server world only; never on a server)
            if (_clientMode && id != change.Id && BlockType.IsFalling(change.Id)
                && NearMirroredFallingCube(change.X, change.Y, change.Z, change.Id))
            {
                _falling.ShowLanded(chunk, new Vector3(change.X, change.Y, change.Z), change.Id);
                GroundDust.LandBlock(new Vector3(change.X, change.Y, change.Z), change.Id,
                    JuiceConfig.FallingBlockDustClientFallBlocks, submerged: BlockType.IsFluid(id), _debris,
                    _chunkManager.ColumnSource);
            }
            // The server's lava hardening into its rock: steam, like a local hardening
            if (_clientMode && change.Id != 0 && BlockType.IsFluid(id) && BlockType.HardensToById[id] == change.Id)
                _netHardened.Add(new Vector3(change.X, change.Y, change.Z));
            // A defeated tower's collapse falling in: the same chips, thrown blocks and rumble as singleplayer's;
            // a garden statue breaking, and the slab of a burial chamber sliding
            if (_clientMode)
            {
                _world.CollapseEffects?.OnCellChanged(change.X, change.Y, change.Z, id, change.Id);
                _world.StatueCrumbles?.OnCellChanged(change.X, change.Y, change.Z, id, change.Id);
                _world.ChamberSeals?.OnCellChanged(change.X, change.Y, change.Z, id, change.Id);
            }
            if (BlockType.ById[change.Id]?.HandStation is { } hand)
                _querns.Ensure(change.X, change.Y, change.Z, hand);
            // Chop damage belongs to the wood that was there (the server forgets it the same way)
            if (!BlockType.IsTreeWood(change.Id))
                _chunkManager.ChopDamage.Clear(change.X, change.Y, change.Z);
            if (id != change.Id)
                _chunkManager.Wear.Clear(change.X, change.Y, change.Z);
        }

        _netCells.FlushDirty(_chunkManager);

        if (_netHardened.Count > 0)
            Ambient.PuffSteam(_netHardened);
    }

    /// <summary>
    /// Reconciles the client's mobs and drops with a server snapshot: mobs are spawned, updated or
    /// removed by network id, drops are rebuilt wholesale. Only a client calls this; it never ticks
    /// the mob AI, so the entities it holds are server state drawn in place. In a client world the
    /// snapshot's primed TNT and falling blocks become display-only mirrors too (TNT by network id,
    /// falling cubes wholesale); any other world ignores them, since its own Update would tick and
    /// detonate them.
    /// </summary>
    /// <param name="selfId">This client's own player id, whose throws it draws itself and so skips here.</param>
    internal void ApplyNetworkEntities(IReadOnlyList<NetEntity> entities, int selfId = 0)
    {
        SelfId = selfId;
        _netMobsSeen.Clear();
        foreach (var entry in entities)
        {
            if (!NetEntity.IsMob(entry.Kind))
                continue;
            _netMobsSeen.Add(entry.Id);
            if (_netMobs.TryGetValue(entry.Id, out var existing) && KindMatches(existing, entry))
            {
                // A client never damages a mob itself: a hit shows up as the health drop between
                // two snapshots, and that drop is what its damage number floats
                var before = existing.Health;
                MirrorDanger(existing, entry.Danger);
                // The mount this client rides goes where its own ride puts it, not where the server last saw it
                if (existing is Pharaoh pharaoh) pharaoh.MirrorNet(entry.ItemId);
                if (existing is GardenBoss garden) garden.MirrorNet(entry.ItemId);
                if (existing is Animal { IsCarriedHere: true } carried) carried.NetworkSetHealth(entry.Health);
                else existing.NetworkSetState(entry.Position, entry.Yaw, HealthOf(existing, entry), VelocityOf(existing, entry));
                existing.MirrorGuard(entry.Guard);
                existing.Effects.SetMirrorMask(entry.Effects);
                // Its phase stretches its wind-ups, so it is taken before the attack count
                if (existing is MagmaElemental elemental) elemental.MirrorNet(entry.ItemId, entry.Position.Y);
                // A realm mob's attack count moving means the server started an attack: play its clip
                if (existing is RealmMob realm) realm.MirrorAttackCount(entry.Ammo);
                if (existing is Animal animal)
                {
                    if (!animal.IsCarriedHere) animal.MirrorNetPosture((byte)entry.ItemId);
                    animal.MirrorBond(entry.Bond);
                }
                if (existing is Goblin goblin) goblin.MirrorDormant((entry.ItemId & Goblin.DormantNetBit) != 0);
                if (existing is CrawlerMob crawling) crawling.MirrorSurface(CrawlerMob.SurfaceOf(entry.ItemId));
                if (existing is Sandworm worm)
                {
                    worm.MirrorPhase(PhaseOf(entry.Ammo));
                    worm.MirrorBlow(entry.ItemId);
                }
                if (existing is SkeletonKing king) king.MirrorNet(entry.ItemId);
                if (existing is Galeraptor raptor) raptor.MirrorPhase(entry.ItemId);
                if (existing is Mummy mummy) mummy.MirrorNet(entry.ItemId);
                if (existing is GardenMob gardenMob) gardenMob.MirrorNet(entry.ItemId);
                if (existing is TrainingDummy dummy) MirrorDummy(dummy, entry);
                if (!_serverMode && existing.Health < before)
                    Strikes.ShowDamageNumber(existing, before - existing.Health);
                continue;
            }

            if (existing != null)
                RemoveNetMob(entry.Id);
            if (SpawnNetMob(entry) is { } mob)
                _netMobs[entry.Id] = mob;
        }

        _netMobRemovals.Clear();
        foreach (var id in _netMobs.Keys.Where(id => !_netMobsSeen.Contains(id)))
            _netMobRemovals.Add(id);

        foreach (var id in _netMobRemovals)
        {
            // The server stops listing a mob the moment it dies, so the killing blow never shows as a
            // drop; one leaving near the camera (far inside every despawn radius) died, and floats
            // the health it had left (a dummy was only taken down)
            if (!_serverMode && _netMobs.TryGetValue(id, out var gone) && gone is { Health: > 0, IsFixture: false }
                && Vector3.DistanceSquared(gone.Position, Camera.Position)
                <= MobConfig.DamageNumberDeathRangeBlocks * MobConfig.DamageNumberDeathRangeBlocks)
                Strikes.ShowDamageNumber(gone, gone.Health);
            RemoveNetMob(id);
        }

        ApplySandwormTargets(entities);
        ApplyQuicksand(entities);
        ApplyBossMarks(entities);

        ApplyNetworkDrops(entities);

        if (_clientMode)
        {
            ApplyNetworkMirrors(entities);
            ApplyNetworkProjectiles(entities, selfId);
            Lures.Apply(entities);
        }

        _world.RefreshMobs();
    }

    /// <summary>
    /// The snapshot's drops, reconciled by network id: a loose drop already mirrored under the same id and item takes
    /// the new position and velocity (<see cref="ItemDrop.MirrorSetState"/>, so its spin carries on and it glides,
    /// <see cref="AnimateMirrors"/>); a new, changed or stuck one is mirrored afresh, an unlisted one goes.
    /// </summary>
    private void ApplyNetworkDrops(IReadOnlyList<NetEntity> entities)
    {
        _netDropsSeen.Clear();
        foreach (var netEntity in entities)
        {
            if (netEntity.Kind != NetEntityKind.Drop) continue;
            var itemId = BlockTables.RequireAssigned(netEntity.ItemId);
            var stick = (DropStick)netEntity.Ammo;
            _netDropsSeen.Add(netEntity.Id);
            // A drop's merged stack size; an instance drop is always one
            var count = Math.Max(1, netEntity.Health);
            if (_netDrops.TryGetValue(netEntity.Id, out var existing))
            {
                // Hot metal that cooled in water stays the drop it was, which is what its steam is told by
                if (HotMetals.IsHot(existing.BlockId) && HotMetals.ColdOf(existing.BlockId) == itemId) existing.CoolInto(itemId);
                if (existing.BlockId == itemId && existing.Stick == stick && stick == DropStick.None)
                {
                    existing.MirrorSetState(netEntity.Position, netEntity.Velocity);
                    if (existing.Instance == null) existing.Count = count;
                    continue;
                }
                // A stuck drop stays put until it moves (one riding a mob's body moves with it)
                if (existing.BlockId == itemId && existing.Stick == stick && existing.Position == netEntity.Position)
                    continue;
                _dropManager.Remove(existing);
                _netDrops.Remove(netEntity.Id);
            }

            var spawned = stick is DropStick.Terrain or DropStick.Body
                ? _dropManager.SpawnRestoredStuck(itemId, netEntity.Position, netEntity.Velocity, stick == DropStick.Body, 0f)
                : _dropManager.SpawnRestored(itemId, netEntity.Position, netEntity.Velocity, 0f, netEntity.Instance == null ? null
                    : UI.InventoryPanel.InventorySaveCodec.ImportInstance(0, netEntity.Instance, new List<string>()), count: count);
            if (!spawned) continue;
            var drop = _dropManager.Drops[^1];
            drop.MirrorSetState(netEntity.Position, netEntity.Velocity);
            _netDrops[netEntity.Id] = drop;
        }

        _netDropRemovals.Clear();
        foreach (var id in _netDrops.Keys.Where(id => !_netDropsSeen.Contains(id)))
            _netDropRemovals.Add(id);
        foreach (var id in _netDropRemovals)
        {
            _dropManager.Remove(_netDrops[id]);
            _netDrops.Remove(id);
        }
    }

    /// <summary>Advances the mirrored drops between snapshots (spin clock and glide); a client frame's tick, after the
    /// mobs' and remote players' own.</summary>
    internal void AnimateMirrors(float deltaTime)
    {
        foreach (var drop in _netDrops.Values)
            drop.AnimateMirror(deltaTime);
    }

    /// <summary>
    /// A client's primed TNT and falling cubes from a server snapshot, each kept by network id: one already mirrored
    /// takes the new position, velocity and (a TNT) fuse (its strobe clock carries on), a new one is mirrored where it
    /// was reported, an unlisted one goes. Between snapshots both glide on by their own physics
    /// (<see cref="World.UpdateClient"/>), but neither lands nor detonates here.
    /// </summary>
    private void ApplyNetworkMirrors(IReadOnlyList<NetEntity> entities)
    {
        _netTntSeen.Clear();
        // The last snapshot's cubes stay known for one more, so a cube's cell write is recognized
        // whichever of its EntityList and BlockChanges arrives first
        _netFallingPrevious.Clear();
        _netFallingPrevious.AddRange(_netFalling);
        _netFalling.Clear();
        _netFallingSeen.Clear();
        foreach (var netEntity in entities)
        {
            if (netEntity.Kind == NetEntityKind.FallingBlock)
            {
                var blockId = BlockTables.RequireAssigned(netEntity.ItemId);
                _netFalling.Add((netEntity.Position, blockId));
                _netFallingSeen.Add(netEntity.Id);
                if (!_netFallingCubes.TryGetValue(netEntity.Id, out var cube) || cube.BlockId != blockId)
                    _netFallingCubes[netEntity.Id] = cube = new FallingBlock(netEntity.Position, blockId);
                cube.MirrorSetState(netEntity.Position, netEntity.Velocity);
                continue;
            }
            if (netEntity.Kind != NetEntityKind.PrimedTnt)
                continue;

            // Milliseconds on the wire; a fuse is never shorter than what is left of it, so a bad
            // pair cannot divide the flash by zero
            var duration = Math.Max(netEntity.Ammo, 1) / 1000f;
            var remaining = Math.Clamp(netEntity.Health, 0, Math.Max(netEntity.Ammo, 1)) / 1000f;
            _netTntSeen.Add(netEntity.Id);
            if (!_netTnt.TryGetValue(netEntity.Id, out var existing))
                _netTnt[netEntity.Id] = existing = VoxelEngine.Entities.PrimedTnt.Mirror(netEntity.Position,
                    BlockTables.RequireAssigned(netEntity.ItemId), duration, remaining);
            existing.MirrorSetState(netEntity.Position, remaining, netEntity.Velocity);
        }

        _netFallingRemovals.Clear();
        foreach (var id in _netFallingCubes.Keys)
            if (!_netFallingSeen.Contains(id)) _netFallingRemovals.Add(id);
        foreach (var id in _netFallingRemovals)
            _netFallingCubes.Remove(id);

        _netTntRemovals.Clear();
        foreach (var id in _netTnt.Keys.Where(id => !_netTntSeen.Contains(id)))
            _netTntRemovals.Add(id);

        foreach (var id in _netTntRemovals)
        {
            // The server drops a cube only when it detonates, so a mirror leaving the snapshot with
            // its locally burnt fuse spent is a blast: shake the camera at its last position
            if (_netTnt.Remove(id, out var gone)
                && gone.FuseRemaining <= JuiceConfig.BlastMirrorFuseSlackSeconds)
                Ambient.ShakeForBlast(gone.Position);
        }

        _tntManager.ReplaceMirrors(_netTnt.Values);
        _falling.ReplaceMirrors(_netFallingCubes.Values);
    }

    /// <summary>
    /// A client's projectiles from a server snapshot: one already mirrored under the same id takes the new position and
    /// velocity, a new one is mirrored there, an unlisted one (it hit, landed or ran out) goes. Its own throws, which it
    /// draws itself, are skipped.
    /// </summary>
    private void ApplyNetworkProjectiles(IReadOnlyList<NetEntity> entities, int selfId)
    {
        _netProjectilesSeen.Clear();
        foreach (var netEntity in entities)
        {
            if (netEntity.Kind != NetEntityKind.Projectile || (selfId != 0 && netEntity.Ammo == selfId)) continue;
            _netProjectilesSeen.Add(netEntity.Id);
            if (_netProjectiles.TryGetValue(netEntity.Id, out var existing))
                existing.MirrorSetState(netEntity.Position, netEntity.Velocity);
            else
                _netProjectiles[netEntity.Id] = new ThrownProjectile(BlockTables.RequireAssigned(netEntity.ItemId),
                    netEntity.Position, netEntity.Velocity, 0f, 1f, gravityScale: netEntity.Yaw)
                {
                    Critical = (netEntity.Health & NetEntity.NetProjectileCritical) != 0,
                    Draw = NetEntity.DrawOf(netEntity.Health),
                    BowId = BowInHandsOf(netEntity.Ammo),
                };
        }

        _netProjectileRemovals.Clear();
        foreach (var id in _netProjectiles.Keys)
            if (!_netProjectilesSeen.Contains(id)) _netProjectileRemovals.Add(id);
        foreach (var id in _netProjectileRemovals)
            _netProjectiles.Remove(id);
        _netProjectileList.Clear();
        _netProjectileList.AddRange(_netProjectiles.Values);
    }

    // The bow another player has in hand as its arrow is first heard of, for the look of the shot; 0 for a mob or none
    private ushort BowInHandsOf(int playerId)
    {
        if (playerId == 0) return 0;
        foreach (var remote in _remotePlayers)
        {
            if (remote.Id != playerId) continue;
            if (ItemRegistry.TryGet(remote.HeldId)?.Bow != null) return remote.HeldId;
            return ItemRegistry.TryGet(remote.OffhandId)?.Bow != null ? remote.OffhandId : (ushort)0;
        }
        return 0;
    }

    /// <summary>Flies the mirrored projectiles on along their velocity (and gravity) between snapshots; one that strikes a
    /// block rests there until the server's next snapshot drops it. It never hits anything: the server bills the hits.</summary>
    internal void AdvanceProjectiles(float deltaTime)
    {
        for (var i = 0; i < _netProjectileList.Count; i++)
        {
            var projectile = _netProjectileList[i];
            if (!projectile.Landed) projectile.Update(deltaTime, _chunkManager, null, out _);
        }
    }

    /// <summary>Whether a falling-cube mirror of <paramref name="blockId"/> from the newest or the
    /// previous snapshot sat within a block and a half of cell (x, y, z): the cube that just wrote
    /// itself back there.</summary>
    private bool NearMirroredFallingCube(int x, int y, int z, ushort blockId)
    {
        var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        const float reach = 1.5f * 1.5f;
        return
            _netFalling.Any(c => c.BlockId == blockId && Vector3.DistanceSquared(c.Center, center) <= reach)
            || _netFallingPrevious.Any(c => c.BlockId == blockId && Vector3.DistanceSquared(c.Center, center) <= reach);
    }

    /// <summary>
    /// A client replaces its station mirrors with the server's snapshot: the fires, quern tops,
    /// kilns and pours it draws are the server's, which alone runs them.
    /// </summary>
    internal void ApplyNetworkStations(PacketReader reader) => StationNetCodec.ReadWorld(reader,
        _campfires, _querns, _kilns, _casting, _world.Smithing, _world.Towers, _world.ChestLids, _world.Stumps, _world.StandingCrucibles, _world.IngotPiles,
        _world.Power, _world.Machines, _world.Pipes.Ports, _world.FluidPipes.Ports, _world.Works, _world.Pyramids,
        _world.Gardens, _world.Shrines, _world.CharcoalPiles, _world.Taps, _world.StationTools, _world.Electricity.Networks,
        _world.Sites);

    /// <summary>
    /// A client mirrors the health the server's <see cref="NetMessage.PlayerStatus"/> reports: the
    /// server alone bills falls, lava and mob hits, so a lower value is taken as damage (the flash
    /// and a shake sized like singleplayer's) and a higher one (a respawn) is restored outright.
    /// A drop that came with a cold hit (<paramref name="coldHit"/>) is billed as the cold's, which flashes the frost
    /// crystals instead of the screen, as in singleplayer. Only a client calls this; anywhere else the world owns its own
    /// pool.
    /// </summary>
    internal void ApplyNetworkHealth(int health, bool coldHit = false)
    {
        if (!_clientMode)
            return;
        // The pool's size follows the mirrored gear, so the server's health is not clamped below it
        LocalPlayer.ApplyGear(simulatesMana: false);
        var current = _health.Health;
        if (health < current)
        {
            var damage = current - health;
            if (coldHit)
                _health.TakeDamage(damage, DamageSource.Cold);
            else
                _health.TakeDamage(damage);
            Camera.AddShake(Math.Clamp(damage / 40f, 0.2f, 1f));
            LocalPlayer.NotifyPlayerHurt(fromMob: true);
        }
        else if (health > current)
        {
            _health.Restore(health);
        }
    }

    /// <summary>A client shows the air the server's status reports; the server alone drains and
    /// refills it, so nothing is simulated here.</summary>
    internal void ApplyNetworkAir(int airStep)
    {
        if (_clientMode)
            _health.Breath.SetNetStep(airStep);
    }

    /// <summary>A client shows the mana the server's status reports; the server alone regenerates
    /// and spends it, so nothing is simulated here.</summary>
    internal void ApplyNetworkMana(int mana, int maxMana)
    {
        if (_clientMode)
            _health.Mana.SetNet(mana, maxMana);
    }

    /// <summary>A client shows the status effects the server's status reports (an effect bitmask,
    /// unknown bits dropped); the server alone ticks them, so a mirrored effect never deals damage
    /// here, while the physics and the attack pace still read its factors.</summary>
    internal void ApplyNetworkEffects(uint mask)
    {
        if (_clientMode)
            _health.Effects.SetMirrorMask(mask);
    }

    /// <summary>A client takes the eye's cave biome and its glow the server's status reports (CB-3): the server alone
    /// reads them, since a client has no seed and its streamed columns carry no surface biome.</summary>
    internal void ApplyNetworkCaveBiome(CaveBiome biome, byte glow)
    {
        if (_clientMode)
            _world.LocalPlayer.MirrorCaveBiome(biome, glow);
    }

    /// <summary>A client shows the climate's gauges and cold hits the server's status reports; the server alone steps
    /// them (and bills their harm), so the mirror only feeds the HUD gauge, the haze and frost crystals with their hit
    /// flash, the cold's slowdown (<see cref="ClimateExposure.MoveFactor"/>) and the warning line.
    /// True when the hit count moved: the health drop in the same status is the cold's, which
    /// <see cref="ApplyNetworkHealth"/> then bills as such.</summary>
    internal bool ApplyNetworkClimate(byte heat, byte cold, byte coldHits) =>
        _clientMode && _health.Exposure.SetNet(heat, cold, coldHits);

    /// <summary>A client takes the surface biome under its eye from the server's status, for the same reason.</summary>
    internal void ApplyNetworkSurfaceBiome(Biome biome, bool inBambooForest)
    {
        if (_clientMode)
            _world.LocalPlayer.MirrorSurfaceBiome(biome, inBambooForest);
    }

    // A worm's phase rides the ammo field; an out-of-range byte reads as the first phase
    private static SandwormPhase PhaseOf(int ammo) =>
        Enum.IsDefined((SandwormPhase)ammo) ? (SandwormPhase)ammo : SandwormPhase.Thump;

    // The server's body segments and the point each digging worm is about to surface at: both share their worm's id; a
    // worm with no target this snapshot has nothing to telegraph
    private void ApplySandwormTargets(IReadOnlyList<NetEntity> entities)
    {
        foreach (var mob in _netMobs.Values)
            if (mob is Sandworm worm) worm.ClearMirrorTarget();
        foreach (var entry in entities)
        {
            if (entry.Kind is not (NetEntityKind.SandwormTarget or NetEntityKind.SandwormSegment)) continue;
            if (!_netMobs.TryGetValue(entry.Id, out var mob) || mob is not Sandworm worm) continue;
            if (entry.Kind == NetEntityKind.SandwormSegment)
                worm.Chain.Set(entry.Ammo, entry.Position);
            else
                worm.MirrorTarget(entry.Position, entry.Yaw, Math.Clamp(entry.Health / 1000f, 0f, 1f), entry.Position + entry.Velocity);
        }
    }

    private readonly List<QuicksandPool> _quicksand = [];

    // The pools of quicksand and venom a sandworm left, the whole list each snapshot
    private void ApplyQuicksand(IReadOnlyList<NetEntity> entities)
    {
        if (_sandworms == null) return;
        _quicksand.Clear();
        foreach (var entry in entities)
            if (entry.Kind == NetEntityKind.Quicksand) _quicksand.Add(new QuicksandPool(entry.Position, entry.Health / 1000f,
                entry.Ammo == (int)SandwormPoolKind.Venom ? SandwormPoolKind.Venom : SandwormPoolKind.Quicksand));
        _sandworms.MirrorQuicksand(_quicksand);
    }

    private readonly List<MagmaMark> _magmaMarks = [];
    private readonly List<GardenMark> _gardenMarks = [];
    private readonly List<PharaohMark> _pharaohMarks = [];

    // The live ground marks of each boss, entries sharing its id: a mirror holds exactly the ones this snapshot lists (none
    // when it lists none)
    private void ApplyBossMarks(IReadOnlyList<NetEntity> entities)
    {
        foreach (var (id, mob) in _netMobs)
            switch (mob)
            {
                case MagmaElemental boss:
                    Collect(entities, NetEntityKind.MagmaMark, id, _magmaMarks, NetMagmaMark.Unpack);
                    boss.MirrorMarks(_magmaMarks);
                    break;
                case GardenBoss boss:
                    Collect(entities, NetEntityKind.GardenMark, id, _gardenMarks, NetGardenMark.Unpack);
                    boss.MirrorMarks(_gardenMarks);
                    break;
                case Pharaoh boss:
                    Collect(entities, NetEntityKind.PharaohMark, id, _pharaohMarks, NetPharaohMark.Unpack);
                    boss.MirrorMarks(_pharaohMarks);
                    break;
            }
    }

    private delegate TMark MarkReader<out TMark>(in NetEntity entry);

    private static void Collect<TMark>(IReadOnlyList<NetEntity> entities, NetEntityKind kind, int id, List<TMark> marks,
        MarkReader<TMark> read)
    {
        marks.Clear();
        foreach (var entry in entities)
            if (entry.Kind == kind && entry.Id == id) marks.Add(read(entry));
    }

    // A slime mirror also has to be the reported size (the ammo field) and a skeleton its reported look or a cave mob
    // its reported tier (the item id), since each is fixed for life
    private static bool IsSpider(Mob mob, SpiderKind kind, NetEntity entry) =>
        mob is Spider spider && spider.Kind == kind && spider.Tier == CaveDifficulty.Clamp((byte)entry.ItemId);

    private static bool KindMatches(Mob mob, NetEntity entry) => entry.Kind switch
    {
        NetEntityKind.Slime => mob is Slime slime && slime.Size == SlimeSize.Clamp(entry.Ammo),
        NetEntityKind.Goblin => mob is Goblin { IsChieftain: false },
        NetEntityKind.GoblinChieftain => mob is Goblin { IsChieftain: true },
        NetEntityKind.Hellbrute => mob is Hellbrute,
        NetEntityKind.Cinderwitch => mob is Cinderwitch,
        NetEntityKind.Galeraptor => mob is Galeraptor,
        NetEntityKind.Cloudgolem => mob is Cloudgolem,
        NetEntityKind.Sandworm => mob is Sandworm,
        NetEntityKind.Skeleton => mob is Skeleton skeleton
                                  && Skeleton.PackLook(skeleton.Role, skeleton.Outfit) == SkeletonLookOf((byte)entry.ItemId),
        NetEntityKind.SkeletonKing => mob is SkeletonKing,
        NetEntityKind.Shardling => mob is Shardling shardling && shardling.Tier == CaveDifficulty.Clamp((byte)entry.ItemId),
        NetEntityKind.Sporeling => mob is Sporeling sporeling && sporeling.Tier == CaveDifficulty.Clamp((byte)entry.ItemId),
        NetEntityKind.Magmaborn => mob is Magmaborn magmaborn && magmaborn.Tier == CaveDifficulty.Clamp((byte)entry.ItemId),
        NetEntityKind.Spider => IsSpider(mob, SpiderKind.Regular, entry),
        NetEntityKind.SpiderBroodmother => IsSpider(mob, SpiderKind.Broodmother, entry),
        NetEntityKind.Spiderling => IsSpider(mob, SpiderKind.Spiderling, entry),
        NetEntityKind.Scorpion => mob is Scorpion scorpion && scorpion.Tier == CaveDifficulty.Clamp((byte)entry.ItemId),
        NetEntityKind.CinderKnight => mob is CinderKnight knight && knight.Tier == CaveDifficulty.Clamp((byte)entry.ItemId),
        NetEntityKind.Ashcaller => mob is Ashcaller caller && caller.Tier == CaveDifficulty.Clamp((byte)entry.ItemId),
        NetEntityKind.MagmaElemental => mob is MagmaElemental,
        NetEntityKind.Mummy => mob is Mummy,
        NetEntityKind.Pharaoh => mob is Pharaoh,
        NetEntityKind.TrainingDummy => mob is TrainingDummy,
        NetEntityKind.WokenStatue => mob is WokenStatue,
        NetEntityKind.Thornling => mob is Thornling,
        NetEntityKind.SpitterBloom => mob is SpitterBloom bloom && bloom.Face == SpitterBloom.FaceIn(entry.ItemId),
        NetEntityKind.MossBoar => mob is MossBoar,
        NetEntityKind.DriftSpore => mob is DriftSpore,
        NetEntityKind.OldBloom => mob is OldBloom,
        NetEntityKind.AntleredOne => mob is AntleredOne,
        NetEntityKind.ForestEnt => mob is ForestEnt,
        _ => NetEntity.TryGetWildlife(entry.Kind, out var species) && mob is Animal animal && animal.Kind == species,
    };

    // A skeleton's look byte as a mirror built from it would pack it again
    private static byte SkeletonLookOf(byte itemId)
    {
        Skeleton.UnpackLook(itemId, out var role, out var outfit);
        return Skeleton.PackLook(role, outfit);
    }

    private Mob? SpawnNetMob(NetEntity entry)
    {
        Mob? mob = entry.Kind switch
        {
            // A slime's size rides the goblin-only ammo field (NetEntity)
            NetEntityKind.Slime => _slimes?.Spawn(entry.Position, entry.Ammo),
            NetEntityKind.Goblin => _goblins?.Spawn(entry.Position, entry.Ammo, (byte)entry.ItemId),
            NetEntityKind.GoblinChieftain => _goblins?.SpawnChieftain(entry.Position),
            // A hell mob's layer, and so its pool, follows from where it is first seen, as on the server
            NetEntityKind.Hellbrute => _hellMobs?.Spawn(Hellbrute.EntityName, entry.Position),
            NetEntityKind.Cinderwitch => _hellMobs?.Spawn(Cinderwitch.EntityName, entry.Position),
            // Likewise a sky mob's zone tier, from the column it is first seen over
            NetEntityKind.Galeraptor => _skyMobs?.Spawn(Galeraptor.EntityName, entry.Position),
            NetEntityKind.Cloudgolem => _skyMobs?.Spawn(Cloudgolem.EntityName, entry.Position),
            // The boss mirrors with its chain laid behind its heading, then drags it after the head
            NetEntityKind.Sandworm => _sandworms?.SpawnMirror(entry.Position, entry.Yaw),
            // A skeleton's role and outfit ride the item id, since a mirror cannot derive them from where it stands
            NetEntityKind.Skeleton => SpawnSkeletonMirror(entry),
            // The boss mirrors unbound: its leash, summons and altar bookkeeping stay the server's
            NetEntityKind.SkeletonKing => _kings?.SpawnMirror(entry.Position),
            // A cave mob's depth tier rides the item id too: it was fixed where it spawned, not where it is first seen
            NetEntityKind.Shardling => _caveMobs?.Spawn(Shardling.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.Sporeling => _caveMobs?.Spawn(Sporeling.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.Magmaborn => _caveMobs?.Spawn(Magmaborn.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.Spider => _caveMobs?.Spawn(Spider.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.SpiderBroodmother =>
                _caveMobs?.Spawn(Spider.BroodmotherEntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.Spiderling =>
                _caveMobs?.Spawn(Spider.SpiderlingEntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.Scorpion => _caveMobs?.Spawn(Scorpion.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.CinderKnight => _caveMobs?.Spawn(CinderKnight.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.Ashcaller => _caveMobs?.Spawn(Ashcaller.EntityName, entry.Position, (byte)entry.ItemId),
            NetEntityKind.MagmaElemental => _caveMobs?.Spawn(MagmaElemental.EntityName, entry.Position, 0),
            // A mummy opens with the entrance clip the server says still plays; a pharaoh's pool follows its players
            NetEntityKind.Mummy => _caveMobs?.SpawnMummy(entry.Position, Mummy.EntranceOf(entry.ItemId)),
            NetEntityKind.Pharaoh => _caveMobs?.SpawnPharaoh(entry.Position, entry.Yaw),
            NetEntityKind.TrainingDummy => _world.Dummies.Spawn(entry.Position, entry.Yaw),
            NetEntityKind.WokenStatue => SpawnGardenMirror(WokenStatue.EntityName, entry),
            NetEntityKind.Thornling => SpawnGardenMirror(Thornling.EntityName, entry),
            NetEntityKind.SpitterBloom => SpawnGardenMirror(SpitterBloom.EntityName, entry),
            NetEntityKind.MossBoar => SpawnGardenMirror(MossBoar.EntityName, entry),
            NetEntityKind.DriftSpore => SpawnGardenMirror(DriftSpore.EntityName, entry),
            NetEntityKind.OldBloom => _gardenBosses?.Spawn(OldBloom.EntityName, entry.Position),
            NetEntityKind.AntleredOne => _gardenBosses?.Spawn(AntleredOne.EntityName, entry.Position),
            NetEntityKind.ForestEnt => _world.ForestEntManager?.Spawn(ForestEnt.EntityName, entry.Position),
            // A wild animal's kind names its species
            _ => NetEntity.TryGetWildlife(entry.Kind, out var species)
                ? _wildlife?.Spawn(WildlifeSpecies.NameOf(species), entry.Position)
                : null,
        };
        if (mob != null) MirrorDanger(mob, entry.Danger);
        // A pharaoh's or a garden boss's pool is scaled by its players before its health is taken
        if (mob is Pharaoh pharaoh) pharaoh.MirrorNet(entry.ItemId);
        if (mob is GardenBoss garden) garden.MirrorNet(entry.ItemId);
        mob?.NetworkSetState(entry.Position, entry.Yaw, HealthOf(mob, entry), VelocityOf(mob, entry));
        mob?.MirrorGuard(entry.Guard);
        mob?.Effects.SetMirrorMask(entry.Effects);
        if (mob is MagmaElemental elemental) elemental.MirrorNet(entry.ItemId, entry.Position.Y);
        // The first count only sets it: an attack already under way when first seen is not replayed
        if (mob is RealmMob realm) realm.MirrorAttackCount(entry.Ammo);
        if (mob is Animal spawned)
        {
            spawned.MirrorNetPosture((byte)entry.ItemId);
            spawned.MirrorBond(entry.Bond);
        }
        if (mob is Goblin sleeper)
        {
            if ((entry.ItemId & Goblin.DormantNetBit) != 0) sleeper.FinishSpawn();
            sleeper.MirrorDormant((entry.ItemId & Goblin.DormantNetBit) != 0);
        }
        if (mob is CrawlerMob crawler) crawler.MirrorSurface(CrawlerMob.SurfaceOf(entry.ItemId));
        if (mob is Sandworm worm)
        {
            worm.MirrorPhase(PhaseOf(entry.Ammo));
            worm.MirrorBlow(entry.ItemId, fresh: true);
        }
        if (mob is SkeletonKing king) king.MirrorNet(entry.ItemId);
        if (mob is Galeraptor raptor) raptor.MirrorPhase(entry.ItemId);
        if (mob is Mummy mummy) mummy.MirrorNet(entry.ItemId);
        if (mob is GardenMob gardenMob) gardenMob.MirrorNet(entry.ItemId);
        if (mob is TrainingDummy dummy) MirrorDummy(dummy, entry);
        return mob;
    }

    // A dummy's health field carries its number: its own pool is always full
    private static int HealthOf(Mob mob, NetEntity entry) => mob.IsFixture ? mob.MaxHealth : entry.Health;

    // The Old Bloom, which never moves, takes its hearts from the velocity field
    private static Vector3 VelocityOf(Mob mob, NetEntity entry) =>
        mob is GardenBoss boss ? boss.MirrorVector(entry.Velocity) : entry.Velocity;

    private static void MirrorDummy(TrainingDummy dummy, NetEntity entry) =>
        dummy.MirrorNet(entry.Health / NetEntity.DpsSteps, entry.Ammo, entry.ItemId);

    // A garden mob that hides stands hidden from the first frame, and a bloom grows from the face the item field names
    private GardenMob? SpawnGardenMirror(string name, NetEntity entry) => _world.GardenMobs.Place(name, entry.Position,
        new GardenMobState(GardenMob.IsHiddenIn(entry.ItemId),
            entry.Kind == NetEntityKind.SpitterBloom ? SpitterBloom.FaceIn(entry.ItemId) : GardenFace.Floor),
        spawnIn: true);

    private Skeleton? SpawnSkeletonMirror(NetEntity entry)
    {
        Skeleton.UnpackLook((byte)entry.ItemId, out var role, out var outfit);
        return _skeletons?.Spawn(entry.Position, role, outfit);
    }

    private void RemoveNetMob(int id)
    {
        if (!_netMobs.Remove(id, out var mob))
            return;
        switch (mob)
        {
            case Slime slime: _slimes?.Remove(slime); break;
            case Goblin goblin: _goblins?.Remove(goblin); break;
            case HellMob hellMob: _hellMobs?.Remove(hellMob); break;
            case SkyMob skyMob: _skyMobs?.Remove(skyMob); break;
            case Animal animal: _wildlife?.Remove(animal); break;
            case CaveMob caveMob: _caveMobs?.Remove(caveMob); break;
            case GardenMob gardenMob: _world.GardenMobs.Remove(gardenMob); break;
            case Skeleton skeleton: _skeletons?.Remove(skeleton); break;
            case SkeletonKing king: _kings?.Remove(king); break;
            case Sandworm sandworm: _sandworms?.Remove(sandworm); break;
            case TrainingDummy dummy: _world.Dummies.Remove(dummy); break;
            case ForestEnt ent: _world.ForestEntManager?.Remove(ent); break;
            case GardenBoss garden: _gardenBosses?.Remove(garden); break;
        }
    }

    /// <summary>
    /// Reconciles the remote player set with a server broadcast: upserts each entry (skipping the
    /// client's own id), sounding a swing one of them just started from where they stand, then removes
    /// anyone no longer listed.
    /// </summary>
    internal void SyncRemotePlayers(IReadOnlyList<RemotePlayerSnapshot> snapshot, int selfId)
    {
        _remoteIdsSeen.Clear();
        foreach (var entry in snapshot)
        {
            if (entry.Id == selfId)
                continue;
            _remoteIdsSeen.Add(entry.Id);
            var index = IndexOfRemote(entry.Id);
            RemotePlayer remote;
            if (index < 0)
            {
                remote = new RemotePlayer(entry.Id, entry.Name, Player.Rig) { Look = Looks.Of(entry.Id) };
                _remotePlayers.Add(remote);
            }
            else
            {
                remote = _remotePlayers[index];
                remote.Name = entry.Name;
            }
            var started = remote.SetTarget(entry.Eye, entry.Yaw, entry.Pitch, entry.Flags, entry.Action, entry.ActionSeq,
                entry.Armor, entry.HeldId, entry.HeldLit, entry.OffhandId, entry.OffhandLit, entry.Dead, entry.Effects,
                entry.HeldBait, entry.HeldMolten, entry.HeldFill, entry.OffhandMolten, entry.OffhandFill, entry.PourCell, _world.Casting, entry.Ledge);
            remote.SetStaff(entry.Staff);
            remote.SetTap(entry.TapHole, _chunkManager);
            remote.SetMilking(entry.MilkedId != 0 ? _netMobs.GetValueOrDefault(entry.MilkedId) as Animal : null);
            // A hook thrown whizzes from the thrower, and one biting clanks into its block
            var hookBefore = remote.SetGrapple(entry.Grapple, entry.HookId);
            if (hookBefore == GrappleState.Idle && entry.Grapple.State == GrappleState.Flying)
                _world.Sounds.PlayAt(SfxLibrary.GrappleThrowGroup, entry.Eye);
            else if (hookBefore != GrappleState.Attached && entry.Grapple.State == GrappleState.Attached)
                GrappleSounds.Bite(_world.Sounds, entry.Grapple.Point, _chunkManager);
            // A glider rustles open and shut over them
            var wasGliding = remote.IsGliding;
            remote.SetGlider(entry.GliderId);
            if (remote.IsGliding != wasGliding)
                _world.Sounds.PlayAt(wasGliding ? GlideRules.FoldSfx : GlideRules.OpenSfx, entry.Eye,
                    volume: GlideConfig.RustleVolume);
            if (RemotePlayer.SoundOf(started) is { } sound)
                _world.Sounds.PlayAt(sound, entry.Eye);
            if (remote.TakeLedgeCatch())
                _world.Sounds.PlayAt(SfxLibrary.EquipGroup, entry.Eye, volume: LedgeConfig.GrabVolume);
            if (started == NetPlayerAction.AirJump)
                _world.Ambient.AirJumpPoof(entry.Eye - new Vector3(0f, Camera.EyeHeight, 0f), own: false);
        }

        for (var i = _remotePlayers.Count - 1; i >= 0; i--)
            if (!_remoteIdsSeen.Contains(_remotePlayers[i].Id))
                _remotePlayers.RemoveAt(i);
        // The list names everybody online, however far off, so whoever is missing from it has left
        Looks.Keep(_remoteIdsSeen);
    }

    internal void ClearRemotePlayers()
    {
        _remotePlayers.Clear();
        Looks.Clear();
    }

    private int IndexOfRemote(int id) => _remotePlayers.FindIndex(p => p.Id == id);

    // A mob's danger tier and champion state from the server, before its health so the pool it is clamped to is its own
    private static void MirrorDanger(Mob mob, byte packed)
    {
        var (tier, champion, trait) = RegionDanger.Unpack(packed);
        mob.MirrorDanger(tier, champion, trait);
    }
}
