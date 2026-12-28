using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Commands;
using VoxelEngine.Content;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;
using VoxelEngine.Juice;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Camps;
using VoxelEngine.Simulation.Dummies;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Restoration;
using VoxelEngine.Simulation.SkyFauna;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation;

/// <summary>
/// The per-frame mob job: the players the mobs chase (the local camera, or every connected player on a
/// server), the slime and goblin updates with the damage they deal billed to the local player's pool, the
/// TNT blast shove of the players and mobs, the rebuild of the shared mob list (<see cref="World.Mobs"/>)
/// with its scenario seams. It also runs the battle
/// towers' floor locks and roof altars, whose ritual raises the Skeleton King. Owned by <see cref="World"/>, which runs
/// <see cref="Update"/> inside its entity update; main thread only.
/// </summary>
internal sealed class MobDirector
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly DropManager _dropManager;
    private readonly SlimeManager? _slimes;
    private readonly GoblinManager? _goblins;
    private readonly HellMobManager? _hellMobs;
    private readonly SkyMobManager? _skyMobs;
    private readonly WildlifeManager? _wildlife;
    private readonly CaveMobManager? _caveMobs;
    private readonly VolcanoBoss? _volcanoBoss;
    private readonly PetrifiedRestorer? _restorer;
    private readonly HotMetalQuench? _quench;
    private readonly VolcanoDeck? _volcanoDeck;
    private readonly FoxCaches? _foxCaches;
    private readonly SkeletonManager? _skeletons;
    private readonly SkeletonKingManager? _kings;
    private readonly SandwormManager? _sandworms;
    private readonly GardenBossManager? _gardenBosses;
    private readonly BlockDebrisSystem _debris;
    // The campfire particles a fire bolt's ember trail sheds into; null on a server, which draws nothing
    private readonly FireParticleSystem? _embers;
    private readonly PlayerHealth _health;
    private readonly List<Mob> _mobs;
    private readonly bool _serverMode;
    private readonly bool _clientMode;
    // Where the bodies' status effects convert cells; null on a client, whose effects are mirrors
    private readonly StatusEffectBlockWriter? _statusBlocks;
    // The players the mob managers chase this frame, rebuilt right before they run.
    private readonly List<IMobTarget> _mobTargets = [];
    // The night's goblin camp; null without goblins and on a client, which never pitches one
    private readonly GoblinCamps? _camps;
    private readonly DungeonSleepers? _sleepers;
    private readonly SiteWarmup _sites;
    // The players of _mobTargets whose surroundings' sites are known (SiteWarmup), the ones the site scans look around
    private readonly List<IMobTarget> _siteTargets = [];
    private float _discover;
    private readonly CampfireManager _campfires;
    private readonly MobCaps _caps;

    private Camera Camera => _world.Camera;
    private IReadOnlyList<ServerPlayer> ServerPlayers => _world.ServerPlayers;
    private double LightingTime => _world.LightingTime;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;
    private MobStrikes Strikes => _world.Strikes;

    internal MobDirector(World world, ChunkManager chunkManager, DropManager dropManager, SlimeManager? slimes,
        GoblinManager? goblins, HellMobManager? hellMobs, SkyMobManager? skyMobs, CaveMobManager? caveMobs,
        SkeletonManager? skeletons, SkeletonKingManager? kings, SandwormManager? sandworms, GardenBossManager? gardenBosses,
        BlockDebrisSystem debris,
        FireParticleSystem? embers, PlayerHealth health, List<Mob> mobs, bool serverMode, bool clientMode,
        StatusEffectBlockWriter? statusBlocks, CampfireManager campfires, MobCaps caps, WildlifeManager? wildlife)
    {
        _wildlife = wildlife;
        _sites = new SiteWarmup(world.Searches);
        _campfires = campfires;
        _caps = caps;
        if (goblins != null && !clientMode) _camps = new GoblinCamps(goblins, PitchCampfire);
        // A dungeon's sleepers are laid down and woken only where the world is authoritative; a woken one's bed is vacated
        // through the edit path, so the change is saved and sent
        if (!clientMode)
            _sleepers = new DungeonSleepers((name, feet) => SpawnMob(name, feet),
                (x, y, z, state) => _world.Interactions.WriteCellState(new Vector3(x, y, z), state));
        _hellMobs = hellMobs;
        _skyMobs = skyMobs;
        _caveMobs = caveMobs;
        // The arena's boss is summoned from the authoritative drops, so only where the world is authoritative
        if (caveMobs != null && !clientMode) _volcanoBoss = new VolcanoBoss(caveMobs, dropManager);
        // What was petrified turns back in restoring water, a mob of the Lost Garden wide awake
        if (!clientMode)
        {
            _restorer = new PetrifiedRestorer(chunkManager, dropManager, Release);
            _quench = new HotMetalQuench(chunkManager, dropManager, world.QuestsOf);
        }
        // Its heavy blows break pieces of the arena's deck, and they grow back, through the full edit path
        if (caveMobs != null && !clientMode) _volcanoDeck = new VolcanoDeck(caveMobs, world.RandomTicks.Cells, dropManager);
        // What a shrine fox digs up is laid through the same path, and its chest filled there and then
        if (wildlife != null && !clientMode) _foxCaches = new FoxCaches(world.RandomTicks.Cells, world.Chests);
        _skeletons = skeletons;
        _kings = kings;
        // The king's summons share their tower's living limit with its piles
        _kings?.SummonRoom = (king, wanted) => _world.Towers.TakeSummonRoom(king.Home.Tower, wanted);
        _sandworms = sandworms;
        _gardenBosses = gardenBosses;
        // The room mobs a garden boss calls into its hall
        _gardenBosses?.SpawnAdd = call => _world.GardenMobs.Summon(call);
        _embers = embers;
        _statusBlocks = statusBlocks;
        _world = world;
        _chunkManager = chunkManager;
        _dropManager = dropManager;
        _slimes = slimes;
        _goblins = goblins;
        _debris = debris;
        _health = health;
        _mobs = mobs;
        _serverMode = serverMode;
        _clientMode = clientMode;
    }

    /// <summary>
    /// A goblin camp's lit fire on ground cell (<paramref name="x"/>, <paramref name="groundY"/>, <paramref name="z"/>):
    /// a full branch pile placed on top through the world's placement path (every placement hook runs) and lit to burn
    /// the night (<see cref="MobConfig.GoblinCampFireSeconds"/>). False when the cell above will not take it.
    /// </summary>
    private bool PitchCampfire(int x, int groundY, int z)
    {
        var pile = ContentRegistry.RequireBlock("branch_pile");
        if (!_world.Placer.PlaceBlockAtFace(new Vector3(x, groundY, z), Vector3.UnitY, pile.Id, pile.StackMax, Vector3.UnitZ,
                out var cell))
            return false;
        _campfires.Ignite((int)cell.X, (int)cell.Y, (int)cell.Z, MobConfig.GoblinCampFireSeconds);
        return true;
    }

    /// <summary>The scenario's <c>goblincamp</c> step: pitches a camp at once on the ground of column
    /// (<paramref name="x"/>, <paramref name="z"/>), night or not; how many goblins rose, -1 when none could be pitched.</summary>
    internal int PitchGoblinCamp(int x, int z)
    {
        if (_camps == null || !_world.TryGroundHeight(x, z, out var groundY)) return -1;
        return _camps.Pitch(_chunkManager, x, groundY, z);
    }

    // The edit context a mob target acts through: a connected player's own, else the local player's
    private PlayerContext ContextOf(IMobTarget target) =>
        target is ServerPlayer player ? player.Context : LocalPlayer.LocalContext();

    /// <summary>
    /// Rebuilds the players the mobs chase this frame. Singleplayer: the
    /// local camera, whose TakeHit applies only the knockback, since the mob damage still lands on
    /// this world's own pool. A server: every connected player, each taking its hits on its own pool
    /// (ServerPlayer.TakeHit), never the hovering camera, so nobody online means nobody chased.
    /// </summary>
    internal IReadOnlyList<IMobTarget> RefreshTargets()
    {
        _mobTargets.Clear();
        if (_serverMode)
        {
            var players = ServerPlayers;
            for (var i = 0; i < players.Count; i++)
                _mobTargets.Add(players[i]);
        }
        else
        {
            _mobTargets.Add(Camera);
        }
        return _mobTargets;
    }

    /// <summary>The mob part of the world's entity update: rebuilds the targets, runs the slime, goblin, hell, sky,
    /// skeleton, Skeleton King, sandworm and garden boss managers and bills the damage they dealt, ticks the towers' locks and altars,
    /// then converts the cells the bodies' status effects pulsed (<see cref="ApplyStatusBlockActions"/>).</summary>
    internal void Update(double deltaTime)
    {
        using var _ = TraceRecorder.Zone("mobs.update");
        RefreshTargets();
        _chunkManager.HazardSearches?.Refill();
        // The natural cap grows with the players in play, and a server's players report only positions,
        // so their headings (which the ring spawners lead) are estimated here
        _caps.Players = _mobTargets.Count;
        _caps.WorldTime = LightingTime;
        if (_serverMode)
        {
            var players = ServerPlayers;
            for (var i = 0; i < players.Count; i++)
                players[i].ObserveMotion((float)deltaTime);
        }

        // Slimes hop at the player: an airborne touch bills damage, a grounded one is just
        // shoved aside. The manager only reports the amount; the health pool stays here (a
        // server's players already took theirs through TakeHit).
        if (_slimes != null)
        {
            // The lighting clock's night, so the ring rolls larger slimes after dark
            _slimes.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, DayCycle.NightFactor(LightingTime),
                _serverMode ? null : _debris);
            BillLocalPlayer(_slimes.DamageDealtThisFrame);
        }

        // Goblins lob their flint and then close in for a club swing; like the slimes, the
        // manager only reports the damage and the health pool stays here.
        if (_goblins != null)
        {
            _goblins.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris,
                _slimes?.Slimes,
                aimOrigin: _serverMode || _clientMode ? null : Camera.Position,
                aimDirection: _serverMode || _clientMode ? null : Camera.LastAimDirection,
                aimCharge: _serverMode || _clientMode ? 0f : Camera.ThrowCharge ?? 0f,
                night: DayCycle.NightFactor(LightingTime));
            BillLocalPlayer(_goblins.DamageDealtThisFrame);
            _camps?.Update((float)deltaTime, _chunkManager, _mobTargets, DayCycle.NightFactor(LightingTime));
        }

        // The dungeons' sleepers lie down near the players and wake to them, after the mobs that may have struck them
        _siteTargets.Clear();
        if (!_clientMode)
            foreach (var target in _mobTargets)
                if (_sites.Ready(target.Eye)) _siteTargets.Add(target);
        _sleepers?.Update((float)deltaTime, _chunkManager, _siteTargets, _mobTargets);
        DiscoverDungeons((float)deltaTime);

        // Hell's brutes slam and its casters throw fire bolts (which also set the target burning)
        if (_hellMobs != null)
        {
            _hellMobs.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris,
                _embers);
            BillLocalPlayer(_hellMobs.DamageDealtThisFrame);
        }

        // The animals of the wild graze, flee and, provoked, charge; after dark they sleep
        if (_wildlife != null)
        {
            _wildlife.SetWind(Wind.Direction(LightingTime), _world.WeatherNow.Storm >= WildlifeConfig.WindyStormLevel);
            _wildlife.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris,
                DayCycle.NightFactor(LightingTime));
            BillLocalPlayer(_wildlife.DamageDealtThisFrame);
            _foxCaches?.Update(_wildlife.Mobs, _chunkManager, _wildlife.PlaySound);
            // A lived-in igloo's yeti stands by its fire once someone comes near
            _world.Igloos?.Update((float)deltaTime, _chunkManager, _mobTargets, LightingTime);
            // The paper nests let their wasps out, and send them after whoever hurt one
            _world.WaspNests?.Update((float)deltaTime, _chunkManager, _mobTargets, LightingTime);
        }

        // The sky's galeraptors dive and its golems slam a shockwave into the ground
        if (_skyMobs != null)
        {
            _skyMobs.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris);
            BillLocalPlayer(_skyMobs.DamageDealtThisFrame);
        }

        // The cave biomes' mobs: crystal shardlings throw chilling shards, fungal sporelings burst spores and the
        // magma deep's magmaborn set their target burning
        if (!_clientMode) _world.Stage.Update((float)deltaTime, _mobTargets);
        if (_caveMobs != null)
        {
            _caveMobs.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris,
                DayCycle.NightFactor(LightingTime));
            BillLocalPlayer(_caveMobs.DamageDealtThisFrame);
            // The desert pyramids: their pharaohs and sarcophagi rise, their traps go off, their conquests open them
            if (!_clientMode)
            {
                _world.Pyramids.Update((float)deltaTime, _chunkManager, _mobTargets, _world.Mobs);
                BillLocalPlayer(_world.Pyramids.DamageDealtThisFrame);
            }
            if (!_clientMode)
            {
                _world.Gardens.Update((float)deltaTime, _mobTargets, _siteTargets);
                _world.Statues.Update((float)deltaTime, _mobTargets, _world.DropSpawner, _world.Sounds);
                _world.Puzzles.Update((float)deltaTime, _mobTargets);
            }
            // An ember heart thrown into a volcano arena's opening summons its Magma Elemental
            _volcanoBoss?.Update();
            _volcanoDeck?.Update((float)deltaTime, _chunkManager, _mobTargets);
            // The spider dens wake round whoever stands in one: sacs burst now and then, the broodmother rises
            _world.Dens?.Update((float)deltaTime, _chunkManager, _mobTargets, LightingTime,
                (cell, target) => _world.Edits.RemoveBlock(cell, ContextOf(target), predicted: false));
        }

        // The jungle shrines: stones pass between their bowls, their doors sink, their traps go off and their nests stir
        if (!_clientMode)
        {
            _world.Shrines.Update((float)deltaTime, _chunkManager, _mobTargets, _world.Mobs);
            BillLocalPlayer(_world.Shrines.DamageDealtThisFrame);
        }

        _restorer?.Update((float)deltaTime, _world.Puzzles, _world.Sounds);
        _quench?.Update(_world.Sounds);

        // The Lost Garden's mobs, raised by the dungeon alone, wait hidden, charge, spit and shoot
        _world.GardenMobs.Update((float)deltaTime, _dropManager, _mobTargets, _serverMode ? null : _debris);
        BillLocalPlayer(_world.GardenMobs.DamageDealtThisFrame);

        // The tower's skeletons rake up close and shoot arrows at range; they never spawn on their own
        if (_skeletons != null)
        {
            _skeletons.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris);
            BillLocalPlayer(_skeletons.DamageDealtThisFrame);
        }

        // The tower's piles raise skeletons, and its floor locks open once their floor is cleared
        // (a client's tower mirror has no writer and never ticks)
        if (!_clientMode)
            _world.Towers.Update((float)deltaTime, _chunkManager, _skeletons, _mobTargets,
                _world.Persistence.PendingTowerSkeletons, _world.Persistence.TakeDiscardedTowerSkeletons);

        // The Skeleton King slams, throws bone volleys and summons skeletons; then the altars run their rituals and
        // settle with their kings, after the king update so a kill (or a fade on an empty server) settles this frame
        if (!_clientMode)
        {
            if (_kings != null)
            {
                _kings.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris,
                    _skeletons);
                BillLocalPlayer(_kings.DamageDealtThisFrame);
            }
            _world.Towers.UpdateAltars((float)deltaTime, _kings, _world.Persistence.PendingKingFor);
        }

        // The sandworm boss hunts under the sand, erupts under its target and slides at it
        if (_sandworms != null)
        {
            _sandworms.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris);
            BillLocalPlayer(_sandworms.DamageDealtThisFrame);
        }

        // The Lost Garden's boss fights in its hall, once somebody raised it there
        if (_gardenBosses != null && !_clientMode)
        {
            _gardenBosses.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris);
            BillLocalPlayer(_gardenBosses.DamageDealtThisFrame);
        }

        // The forest ents stand asleep as trees near the players, and fight whoever struck one
        if (_world.ForestEntManager is { } ents && !_clientMode)
        {
            _world.EntGrove?.Update((float)deltaTime, _chunkManager, _siteTargets);
            ents.Update((float)deltaTime, _chunkManager, _dropManager, _mobTargets, _serverMode ? null : _debris);
            BillLocalPlayer(ents.DamageDealtThisFrame);
        }

        _world.Dummies.Update((float)deltaTime);
        FireWearerPassives((float)deltaTime);
        IgniteMobsInCampfires();
        ApplyStatusBlockActions();
    }

    // Every living mob whose feet stand in a lit campfire, or that stands in or on a burning block, catches the burning
    // effect, as the player does (PlayerHealth.UpdateCampfire); a mob immune to burning refuses it in its effect set.
    // Authoritative worlds only.
    private void IgniteMobsInCampfires()
    {
        if (_clientMode || (_campfires.LitCount == 0 && _world.Fires.Count == 0))
            return;
        IgniteInCampfires(_slimes?.Slimes);
        IgniteInCampfires(_goblins?.Goblins);
        IgniteInCampfires(_hellMobs?.Mobs);
        IgniteInCampfires(_skyMobs?.Mobs);
        IgniteInCampfires(_wildlife?.Mobs);
        IgniteInCampfires(_caveMobs?.Mobs);
        IgniteInCampfires(_world.GardenMobs.Mobs);
        IgniteInCampfires(_skeletons?.Mobs);
        IgniteInCampfires(_kings?.Mobs);
        IgniteInCampfires(_sandworms?.Worms);
        IgniteInCampfires(_gardenBosses?.Mobs);
        IgniteInCampfires(_world.ForestEnts);
    }

    private void IgniteInCampfires<T>(IReadOnlyList<T>? mobs) where T : Mob
    {
        if (mobs == null)
            return;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDying || mob.IsDead)
                continue;
            var p = mob.Position;
            if (_campfires.IsBodyInLit(p.X, p.Y - mob.BodyHalfHeight, p.Z, mob.BodyHalfExtent)
                || _world.Fires.Touches(p.X, p.Y - mob.BodyHalfHeight, p.Z, mob.BodyHalfExtent, mob.BodyHalfHeight * 2f))
                StatusEffects.Apply(mob, "burning");
        }
    }

    // The on-damaged and low-health passives of every worn set: the local player's in singleplayer, each connected
    // player's on a server, firing on the mobs around them
    private void FireWearerPassives(float deltaTime)
    {
        if (_serverMode)
        {
            var players = ServerPlayers;
            for (var i = 0; i < players.Count; i++)
                GearPassives.Retaliate(players[i].Status, players[i].Position, _mobs, deltaTime, Random.Shared.NextSingle);
            return;
        }
        GearPassives.Retaliate(_health, Camera.Position, _mobs, deltaTime, Random.Shared.NextSingle);
    }

    // Singleplayer's pool takes what a manager dealt this frame (a server's players already took theirs
    // through TakeHit), with a shake sized by the hit
    private void BillLocalPlayer(int damage)
    {
        if (_serverMode || damage <= 0)
            return;
        _health.TakeDamage(damage, DamageSource.Mob, Camera.LastMobAttacker);
        Camera.AddShake(Math.Clamp(damage / 20f, 0.2f, 1f));
        LocalPlayer.NotifyPlayerHurt(fromMob: true);
    }

    /// <summary>
    /// Drains the block actions every body's status effects pulsed since the last frame (a burning
    /// body's ignite and thaw, a frostburned one's freeze) into <see cref="StatusEffectBlockWriter"/>,
    /// around the body's feet: each living mob, then each target (the local player, or every connected
    /// player). Authoritative worlds only; a client has no writer.
    /// </summary>
    private void ApplyStatusBlockActions()
    {
        if (_statusBlocks == null)
            return;
        _statusBlocks.BeginFrame();
        if (_slimes != null)
            ApplyMobBlockActions(_slimes.Slimes);
        if (_goblins != null)
            ApplyMobBlockActions(_goblins.Goblins);
        if (_hellMobs != null)
            ApplyMobBlockActions(_hellMobs.Mobs);
        if (_skyMobs != null)
            ApplyMobBlockActions(_skyMobs.Mobs);
        if (_wildlife != null)
            ApplyMobBlockActions(_wildlife.Mobs);
        if (_caveMobs != null)
            ApplyMobBlockActions(_caveMobs.Mobs);
        ApplyMobBlockActions(_world.GardenMobs.Mobs);
        if (_skeletons != null)
            ApplyMobBlockActions(_skeletons.Mobs);
        if (_kings != null)
            ApplyMobBlockActions(_kings.Mobs);
        if (_sandworms != null)
            ApplyMobBlockActions(_sandworms.Worms);
        if (_gardenBosses != null)
            ApplyMobBlockActions(_gardenBosses.Mobs);
        ApplyMobBlockActions(_world.ForestEnts);
        for (var i = 0; i < _mobTargets.Count; i++)
        {
            var target = _mobTargets[i];
            if (target.Effects is not { } effects)
                continue;
            var actions = effects.TakeBlockActions();
            if (actions != StatusEffectBlockAction.None)
                _statusBlocks.Apply(target.Eye - new Vector3(0f, Camera.EyeHeight, 0f), actions);
        }
    }

    // One manager's living mobs, with an indexed loop so a frame allocates no enumerator
    private void ApplyMobBlockActions<T>(IReadOnlyList<T> mobs) where T : Mob
    {
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDying)
                continue;
            var actions = mob.Effects.TakeBlockActions();
            if (actions != StatusEffectBlockAction.None)
                _statusBlocks!.Apply(mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f), actions);
        }
    }

    /// <summary>
    /// A TNT blast at <paramref name="center"/> shoves the players and the living mobs in range away
    /// from it (<see cref="BlastImpulse"/>): the local camera in singleplayer, every connected player
    /// on a server (through <see cref="IMobTarget.TakeHit"/>, which queues the knockback the player's
    /// status carries to its client), a creative, flying or dead player being immune; a mob is shoved
    /// sideways, a flying mob along the whole impulse (<see cref="Mob.Shove"/>). The drops, falling cubes and other TNT the blast reached
    /// were already flung by <see cref="TntManager"/>. Gameplay: singleplayer and the server.
    /// </summary>
    internal void PushFromBlast(Vector3 center)
    {
        if (_serverMode)
        {
            var players = ServerPlayers;
            for (var i = 0; i < players.Count; i++)
                PushTargetFromBlast(players[i], center);
        }
        else
        {
            PushTargetFromBlast(Camera, center);
        }

        foreach (var mob in _mobs)
        {
            if (mob.IsDying) continue;
            var impulse = BlastImpulse.At(center, mob.Position, TntManager.BlastRadius);
            var push = mob.Flies ? impulse : impulse with { Y = 0f };
            if (push.LengthSquared() > 1e-6f)
                mob.Shove(push, push.Length());
        }
    }

    // One player's share of a blast, aimed at its body's middle rather than its eye
    private static void PushTargetFromBlast(IMobTarget target, Vector3 center)
    {
        if (target.IsImmune) return;
        var body = target.Eye - new Vector3(0f, Camera.EyeHeight * 0.5f, 0f);
        var impulse = BlastImpulse.At(center, body, TntManager.BlastRadius);
        if (impulse == Vector3.Zero) return;
        var sideways = impulse with { Y = 0f };
        target.TakeHit(0, HitKind.Area, sideways, sideways.Length(), MathF.Max(0f, impulse.Y));
    }

    /// <summary>
    /// Rebuilds <see cref="World.Mobs"/> in place from every mob manager, leaving the dying mobs out.
    /// </summary>
    internal void RefreshMobs()
    {
        _mobs.Clear();
        if (_slimes != null)
            AddLiving(_slimes.Slimes);

        if (_goblins != null)
            AddLiving(_goblins.Goblins);

        if (_hellMobs != null)
            AddLiving(_hellMobs.Mobs);

        if (_skyMobs != null)
            AddLiving(_skyMobs.Mobs);

        if (_wildlife != null)
            AddLiving(_wildlife.Mobs);

        if (_caveMobs != null)
            AddLiving(_caveMobs.Mobs);

        AddLiving(_world.GardenMobs.Mobs);

        if (_skeletons != null)
            AddLiving(_skeletons.Mobs);

        if (_kings != null)
            AddLiving(_kings.Mobs);

        if (_sandworms != null)
            AddLiving(_sandworms.Worms);

        if (_gardenBosses != null)
            AddLiving(_gardenBosses.Mobs);

        AddLiving(_world.ForestEnts);

        AddLiving(_world.Dummies.All);
    }

    // Appends the mobs that are not dying, with an indexed loop so a frame allocates no enumerator.
    private void AddLiving<T>(IReadOnlyList<T> mobs) where T : Mob
    {
        for (var i = 0; i < mobs.Count; i++)
            if (!mobs[i].IsDying)
                _mobs.Add(mobs[i]);
    }

    /// <summary>
    /// Kills every living mob <paramref name="selector"/> picks (<see cref="Mob.Slay"/>), whatever shields it from
    /// a blow; each one's manager then drops its loot and plays its death as for any kill. Returns how many.
    /// </summary>
    internal int KillMobs(MobSelector selector)
    {
        RefreshMobs();
        var killed = 0;
        foreach (var mob in _mobs)
        {
            if (mob.IsDead || mob.IsFixture || !selector.Matches(mob.Type.Name, mob.Position)) continue;
            mob.Slay();
            // A pet nothing can hurt is still there
            if (mob.IsDead) killed++;
        }
        return killed;
    }

    /// <summary>A block of earth was mined at <paramref name="cell"/>: the wildlife manager rolls for an earthworm
    /// in the hole (<see cref="WildlifeManager.TurnUpWorm"/>).</summary>
    public void TurnUpWorm(Vector3 cell)
    {
        if (_wildlife?.TurnUpWorm(_chunkManager, cell, Random.Shared.NextSingle()) != null) RefreshMobs();
    }

    /// <summary>
    /// Spawns one mob of the named entity kind standing with its feet at <paramref name="feet"/>
    /// (the scripted visual tests' <c>spawn</c> op), a forced spawn under the hard mob cap. False
    /// for an unknown name, a kind whose manager does not exist because its content is not
    /// registered, or a full hard cap. <paramref name="size"/> is a slime's size and
    /// <paramref name="tier"/> a cave mob's depth tier (other kinds ignore it); a cave mob given no tier (0) takes the depth tier of its feet (<see cref="CaveDifficulty.TierAt"/>).
    /// </summary>
    internal bool SpawnEntity(string name, Vector3 feet, int size = SlimeSize.Min, int tier = 0) =>
        SpawnMob(name, feet, size, tier) != null;

    /// <summary>
    /// <see cref="SpawnEntity"/>, returning the spawned mob (a goblin chieftain too, by
    /// <see cref="Goblin.ChieftainEntityName"/>), or null when it could not be spawned.
    /// </summary>
    internal Mob? SpawnMob(string name, Vector3 feet, int size = SlimeSize.Min, int tier = 0)
    {
        var mob = SpawnUnlisted(name, feet, size, tier);
        if (mob != null) RefreshMobs();
        return mob;
    }

    // A mob let out of its stone by restoring water, its feet at a point; false when there is no room for it
    private bool Release(string name, Vector3 feet)
    {
        if (GardenMobManager.HeightOf(name) > 0f) return _world.GardenMobs.TrySpawnAwake(name, feet);
        if (SpawnMob(name, feet) is not { } mob) return false;
        (mob as Hummingbird)?.RiseFromStone();
        return true;
    }

    private Mob? SpawnUnlisted(string name, Vector3 feet, int size, int tier)
    {
        if (string.Equals(name, "slime", StringComparison.OrdinalIgnoreCase))
            return _slimes?.Spawn(feet + new Vector3(0f, Slime.HalfExtentFor(size), 0f), size);
        if (string.Equals(name, "goblin", StringComparison.OrdinalIgnoreCase))
            return _goblins?.Spawn(feet + new Vector3(0f, Goblin.Height * 0.5f, 0f));
        if (string.Equals(name, Goblin.ChieftainEntityName, StringComparison.OrdinalIgnoreCase))
            return _goblins?.SpawnChieftain(_goblins.ChieftainCenterAt(feet));
        if (_hellMobs != null && HellMobManager.HeightOf(name) > 0f)
            return _hellMobs.Spawn(name, feet + new Vector3(0f, HellMobManager.HeightOf(name) * 0.5f, 0f));
        if (_wildlife != null && WildlifeSpecies.HeightOf(name) > 0f)
            return _wildlife.Spawn(name, feet + new Vector3(0f, WildlifeSpecies.HeightOf(name) * 0.5f, 0f));
        if (_skyMobs != null && SkyMobManager.HeightOf(name) > 0f)
            return _skyMobs.Spawn(name, feet + new Vector3(0f, SkyMobManager.HeightOf(name) * 0.5f, 0f));
        if (_caveMobs != null && CaveMobManager.HeightOf(name) > 0f)
        {
            // A scenario's tier overrides the depth tier
            var caveTier = tier > 0 ? tier : CaveDifficulty.TierAt(feet.Y);
            var cave = _caveMobs.Spawn(name, feet + new Vector3(0f, CaveMobManager.HeightOf(name) * 0.5f, 0f), caveTier);
            // A summoned mummy stays out by day as long as one that rose by day, instead of sinking at once
            if (cave is Mummy mummy) mummy.KeepOutFor(PyramidMobConfig.DayRiserStaySeconds);
            return cave;
        }
        if (GardenMobManager.HeightOf(name) > 0f)
            return _world.GardenMobs.TrySpawn(name, feet, out var garden) ? garden : null;
        if (_skeletons != null && SkeletonManager.HeightOf(name) > 0f)
        {
            // The named kind's role, in an outfit rolled like a pile's
            var role = Skeleton.RoleOf(name);
            var outfit = SkeletonOutfit.Roll(role, Random.Shared.NextSingle(), Random.Shared.NextSingle());
            return _skeletons.Spawn(feet + new Vector3(0f, SkeletonManager.HeightOf(name) * 0.5f, 0f), role, outfit);
        }
        // A scenario king is bound to no tower: it leashes to where it was spawned
        if (_kings != null && SkeletonKingManager.HeightOf(name) > 0f)
            return _kings.Spawn(feet + new Vector3(0f, SkeletonKingManager.HeightOf(name) * 0.5f, 0f),
                SkeletonKingHome.Unbound(feet));
        // A scenario worm starts burrowed, its head one burrow depth under the given feet (the surface
        // point it will rise at: the terrain top for the [x, z] form of the spawn op)
        if (string.Equals(name, Sandworm.EntityName, StringComparison.OrdinalIgnoreCase) && _sandworms != null)
            return _sandworms.Spawn(new Vector3(feet.X, feet.Y - SandwormConfig.BurrowDepthBlocks, feet.Z));
        // A garden boss placed by hand finds the hall round it by itself
        if (_gardenBosses != null && GardenBossManager.HeightOf(name) > 0f)
            return _gardenBosses.Spawn(name, feet + new Vector3(0f, GardenBossManager.HeightOf(name) * 0.5f, 0f));
        if (ForestEntManager.HeightOf(name) > 0f)
            return _world.ForestEntManager?.Raise(feet, yaw: 0f);
        if (_world.Dummies.Knows(name))
            return _world.Dummies.Spawn(TrainingDummies.CenterAt(feet), yaw: 0f);
        return null;
    }

    // Marks the mapped dungeons each player comes near on their map (authoritative only; a client takes its marks
    // from the inventory snapshot)
    private void DiscoverDungeons(float deltaTime)
    {
        if (_clientMode || (_discover -= deltaTime) > 0f) return;
        _discover = WorldFeatureConfig.DungeonDiscoverSeconds;
        if (!_serverMode)
        {
            if (_sites.Ready(Camera.Position)) DungeonDiscovery.Discover(_world.Inventory.DungeonMarks, Camera.Position);
            return;
        }
        foreach (var player in ServerPlayers)
            if (_sites.Ready(player.Position) && DungeonDiscovery.Discover(player.Inventory.DungeonMarks, player.Position))
                player.InventoryChanged = true;
    }

    /// <summary>A chest at <paramref name="cell"/> was opened: the sleepers of a dungeon holding it wake.</summary>
    internal void AlarmSleepersAt((int X, int Y, int Z) cell) => _sleepers?.AlarmChest(_chunkManager, cell);

    /// <summary>Whether the boss <paramref name="entity"/> could be woken from <paramref name="cell"/> now
    /// (the summon item's rule, the same a client predicts).</summary>
    internal bool CanSummonBoss(string entity, Vector3 cell)
    {
        var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        if (string.Equals(entity, ForestEnt.EntityName, StringComparison.OrdinalIgnoreCase))
            return _world.ForestEntManager?.CanPlantAt(_chunkManager, x, y, z) == true;
        return _sandworms != null && string.Equals(entity, Sandworm.EntityName, StringComparison.OrdinalIgnoreCase)
               && _sandworms.CanSummonAt(_chunkManager, x, y, z);
    }

    /// <summary>Wakes the boss <paramref name="entity"/> from <paramref name="cell"/> when it can be
    /// (authoritative worlds only); false when refused.</summary>
    internal bool SummonBoss(string entity, Vector3 cell)
    {
        if (!CanSummonBoss(entity, cell)) return false;
        var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        Mob? boss = string.Equals(entity, ForestEnt.EntityName, StringComparison.OrdinalIgnoreCase)
            ? _world.ForestEntManager!.Plant(_chunkManager, x, y, z, _siteTargets)
            : _sandworms!.Summon(_chunkManager, x, y, z);
        if (boss == null) return false;
        RefreshMobs();
        return true;
    }

    /// <summary>Scenario seam: turns the live mob nearest <paramref name="near"/> on the ground plane into a champion
    /// with <paramref name="trait"/>; false when there is none.</summary>
    internal bool MakeChampionNear(Vector3 near, ChampionTrait trait)
    {
        RefreshMobs();
        Mob? nearest = null;
        var best = float.PositiveInfinity;
        foreach (var mob in _mobs)
        {
            if (mob.IsDead) continue;
            var d = new Vector2(mob.Position.X - near.X, mob.Position.Z - near.Z).LengthSquared();
            if (d >= best) continue;
            best = d;
            nearest = mob;
        }
        nearest?.MakeChampion(trait);
        return nearest != null;
    }

    /// <summary>Scenario seam: damages every live mob, so a script can film the hit reaction and the death.</summary>
    internal void DamageAllMobs(int amount)
    {
        RefreshMobs();
        foreach (var mob in _mobs)
        {
            if (mob.IsAmbient) continue;
            var hits = mob.HitsTaken;
            mob.TakeDamage(amount);
            Strikes.ShowLandedHit(mob, hits);
        }
    }
}
