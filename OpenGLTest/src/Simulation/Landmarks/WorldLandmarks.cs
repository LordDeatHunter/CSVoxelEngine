using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Igloos;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Shrines;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Dens;

namespace VoxelEngine.Simulation.Landmarks;

/// <summary>
/// What lives in the structures worldgen placed: the battle towers, the desert pyramids, the jungle shrines, the Lost Gardens
/// with their statues and puzzles, the spider dens, the igloos, the wasp nests and the ent groves. Builds and owns their
/// managers and hands them what they write through; <see cref="MobDirector"/> ticks them. Owned by <see cref="World"/>;
/// main thread only.
/// </summary>
internal sealed class WorldLandmarks
{
    private readonly World _world;
    private readonly ChunkManager _chunks;

    /// <summary>The spider dens' egg sacs and broodmothers; null on a client (whose spiders are mirrors) and without cave mobs.</summary>
    internal SpiderDenManager? Dens { get; }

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

    /// <summary>The Lost Gardens' statues: what they hold, where they look and how they crumble; a client's mirrors its
    /// server's.</summary>
    public GardenStatues Statues { get; }

    /// <summary>The Lost Gardens' puzzles at play; a client's mirror their server's.</summary>
    public GardenPuzzles Puzzles { get; }

    /// <summary>The battle towers' floor locks (piles and doors); authoritative worlds tick them, a client's are
    /// display-only mirrors.</summary>
    public TowerManager Towers { get; }

    internal WorldLandmarks(World world, ChunkManager chunks, FluidManager fluids, LeafDecayManager leafDecay,
        FallingBlockManager falling, DropManager drops)
    {
        _world = world;
        _chunks = chunks;
        var mobs = world.Populations;
        var clientMode = world.IsClientMode;
        // Built before the persistence, whose constructor restores the stations (towers included)
        Towers = new TowerManager(clientMode ? null : new TowerBlockWriter(_chunks, fluids, leafDecay,
            falling, _world.Edits.PopUnsupportedAt,
            spillChest: (x, y, z, profile, state) => _world.Stations.Chests.NotifyBlockRemoved(x, y, z, profile, state, drops),
            replaced: (x, y, z, before, after) => _world.Shows?.CollapseEffects.OnCellChanged(x, y, z, before, after)), stage: _world.Stage);
        // The pyramids' own writer (its own frame budget); the conquests are the site lock on every world
        Pyramids = new PyramidManager(clientMode ? null : new TowerBlockWriter(_chunks, fluids, leafDecay,
            falling, _world.Edits.PopUnsupportedAt,
            replaced: (x, y, z, before, after) => _world.Shows?.ChamberSeals.OnCellChanged(x, y, z, before, after)), mobs.CaveMobManager)
        {
            FightHooks = new PharaohFightHooks(_world.Stage, _world.Carrier.Carry, (group, at) => _world.Sounds.PlayAt(group, at)),
        };
        Gardens = new GardenManager(clientMode ? null : new TowerBlockWriter(_chunks, fluids, leafDecay,
            falling, _world.Edits.PopUnsupportedAt), _world.Stage);
        Statues = new GardenStatues(Gardens, _chunks, clientMode ? null : new TowerBlockWriter(_chunks,
            fluids, leafDecay, falling, _world.Edits.PopUnsupportedAt,
            replaced: (x, y, z, before, after) => _world.Shows?.StatueCrumbles.OnCellChanged(x, y, z, before, after)));
        Shrines = new JungleShrineManager(clientMode ? null : new TowerBlockWriter(_chunks, fluids, leafDecay,
            falling, _world.Edits.PopUnsupportedAt), mobs.CaveMobManager, mobs.WildlifeManager)
        {
            PlaySound = (group, at) => _world.Sounds.PlayAt(group, at),
        };
        _chunks.SiteLock = SiteLocks.Of(Pyramids, Gardens, Shrines, mirrored: clientMode);
        _chunks.ChestLock = SiteLocks.ChestsOf(Towers, Pyramids, Gardens);
        Puzzles = new GardenPuzzles(Gardens, _chunks, _world.Sounds, clientMode ? null : new TowerBlockWriter(_chunks,
            fluids, leafDecay, falling, _world.Edits.PopUnsupportedAt), Statues)
        {
            RoomsOf = static record => record.Progress,
            SpawnDrop = (item, at) => drops.SpawnAt(item, at),
        };
        if (Gardens.Fights is { } fights)
        {
            fights.SpawnMob = mobs.GardenMobs.TrySpawnAwake;
            fights.LivingMobs = () => mobs.GardenMobs.Mobs;
        }
        GardenLife.Connect(Gardens, mobs.GardenMobs, mobs.GardenBossManager, _chunks);
        if (mobs.CaveMobManager != null && !clientMode) mobs.CaveMobManager.SummonGuards = Pyramids.SummonGuards;
        if (mobs.CaveMobManager != null && !clientMode)
        {
            Dens = new SpiderDenManager(mobs.CaveMobManager, mobs.Caps);
            mobs.CaveMobManager.InDen = static point => SpiderDenSites.TryFindAt(point, out _);
        }
        if (mobs.WildlifeManager is { } wildlife && !clientMode)
        {
            wildlife.Trample = new Simulation.Dinosaurs.TRexTrample(_world.Edits);
            Igloos = new IglooDwellers(at => wildlife.Spawn(Yeti.EntityName, at), () => wildlife.Mobs);
            WaspNests = new Simulation.Nests.WaspNests(wildlife.LetOutWasp, () => wildlife.Mobs,
                (x, y, z) => _world.Stations.Campfires.IsLit(x, y, z) || _world.Fires.IsBurning(x, y, z));
        }
        if (mobs.ForestEntManager is { } ents && !clientMode) EntGrove = new EntGrove(ents);
    }

    /// <summary>A body of <paramref name="player"/> landed with its feet at <paramref name="feet"/> after a drop of
    /// <paramref name="drop"/> blocks: the egg sacs it came down on burst (<see cref="SpiderDenManager.NoteLanding"/>).</summary>
    internal void TrampleEggSacs(PlayerContext player, Vector3 feet, float drop) =>
        Dens?.NoteLanding(_chunks, feet, drop, cell => _world.Edits.RemoveBlock(cell, player, predicted: false));

    /// <summary>A player opened the chest at <paramref name="cell"/> (singleplayer's chest input, the server's chest
    /// session): a tower's piles round it rise and its altar's ritual may begin, and a dungeon's sleepers wake.</summary>
    internal void OnChestOpened((int X, int Y, int Z) cell)
    {
        Towers.AlarmPilesNear(cell);
        Towers.BeginRitualFromChest(cell);
        _world.Director.AlarmSleepersAt(cell);
    }

    /// <summary>Clears floor <paramref name="floor"/> of the tower around <paramref name="near"/> at once (the
    /// scenario op): its piles deplete and its tagged skeletons die. Never on a client.</summary>
    public bool ClearTowerFloor(Vector3 near, int floor) => !_world.IsClientMode && Towers.ClearFloor(near, floor, _world.Populations.Skeletons);

    /// <summary>Marks the Skeleton King of the tower around <paramref name="near"/> killed (the <c>towerdefeat</c>
    /// scenario op), so the tower collapses like after a real kill. Never on a client.</summary>
    public bool DefeatTower(Vector3 near) => !_world.IsClientMode && Towers.DefeatAt(near);

    /// <summary>
    /// A click on the tower altar at <paramref name="cell"/>: the authoritative world (singleplayer, or a server
    /// replaying a client's Use intent) begins the ritual when every floor is open (<see cref="TowerManager.BeginRitual"/>,
    /// idempotent); a client only judges it from its mirror (<see cref="TowerManager.JudgeAltar"/>), a prediction for its
    /// toast. <see cref="AltarVerdict.NoTower"/> while the world is not playing.
    /// </summary>
    public AltarVerdict UseAltar(Vector3 cell)
    {
        if (!_world.IsPlaying) return AltarVerdict.NoTower;
        int x = MathUtils.FloorToInt(cell.X), y = MathUtils.FloorToInt(cell.Y), z = MathUtils.FloorToInt(cell.Z);
        return _world.IsClientMode ? Towers.JudgeAltar(x, y, z) : Towers.BeginRitual(x, y, z);
    }
}
