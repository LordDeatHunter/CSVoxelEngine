using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Farming;
using VoxelEngine.Interaction;
using VoxelEngine.Juice;
using VoxelEngine.Magic;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Status;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Items;

/// <summary>
/// The one <see cref="IItemUseWorld"/> implementation: every <see cref="Item"/> override runs its
/// effects through it instead of growing a branch in the world. <see cref="DispatchUse"/> runs an
/// item's use for a player and applies its outcome, and the active tool instance and player it
/// sets are what the interface's inventory tail reads. Owned by <see cref="World"/>; main thread
/// only.
/// </summary>
internal sealed class WorldItemUse : IItemUseWorld
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly DropManager _dropManager;
    private readonly FluidManager _fluidManager;
    private readonly LeafDecayManager _leafDecay;
    private readonly FallingBlockManager _falling;
    private readonly ExplosionManager _explosions;
    private readonly CampfireManager _campfires;
    private readonly KilnManager _kilns;
    private readonly PlayerHealth _health;
    private readonly HotbarPickupPop _hotbarPops;
    private readonly BlockDebrisSystem _debris;
    private readonly bool _clientMode;
    private readonly bool _serverMode;

    private double Now => _world.Clock.Now;
    private Func<float> UseRoll => _world.UseRoll;
    private IReadOnlyList<ServerPlayer> ServerPlayers => _world.ServerPlayers;
    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private BlockEditor Edits => _world.Edits;
    private BlockPlacer Placer => _world.Placer;
    private BlockInteractions Interactions => _world.Interactions;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;

    internal WorldItemUse(World world, ChunkManager chunkManager, DropManager dropManager,
        FluidManager fluidManager, LeafDecayManager leafDecay, FallingBlockManager falling,
        ExplosionManager explosions, CampfireManager campfires, KilnManager kilns,
        PlayerHealth health, HotbarPickupPop hotbarPops, BlockDebrisSystem debris, bool clientMode,
        bool serverMode)
    {
        _world = world;
        _chunkManager = chunkManager;
        _dropManager = dropManager;
        _fluidManager = fluidManager;
        _leafDecay = leafDecay;
        _falling = falling;
        _explosions = explosions;
        _campfires = campfires;
        _kilns = kilns;
        _health = health;
        _hotbarPops = hotbarPops;
        _debris = debris;
        _clientMode = clientMode;
        _serverMode = serverMode;
        Maps = new MapReadings(world);
        Scrolls = new WaystoneScrolls(world);
    }

    // Tool instance the item use dispatcher is currently running for (0 for stackable misc
    // items like flint). Read by the IItemUseWorld tail so overrides never thread it through.
    // Main thread only, set and cleared around each OnUse call.
    private int _activeToolInstance;

    // The player that use runs for (the IItemUseWorld tail's raycasts, creative flag, tool and
    // stack spending), set and cleared with _activeToolInstance; null outside a dispatch, which
    // falls back to the local player.
    private PlayerContext? _activeContext;
    private PlayerContext ActiveContext => _activeContext ?? LocalPlayer.LocalContext();

    /// <summary>The map items' reads, searched in the background and completed through <see cref="World.Searches"/>.</summary>
    internal MapReadings Maps { get; }

    /// <summary>Writing and reading waystone scrolls.</summary>
    internal WaystoneScrolls Scrolls { get; }
    private Inventory ActiveInventory => ActiveContext.Inventory;

    /// <summary>Lights the kiln, bloomery or log pile at <paramref name="cell"/> as a fire starter's strike that landed
    /// would (the scenario <c>prime</c> step). False when nothing there lights.</summary>
    internal bool IgniteAt(Vector3 cell)
    {
        IItemUseWorld use = this;
        return use.IgniteKiln(MathUtils.FloorToInt(cell.X), MathUtils.FloorToInt(cell.Y), MathUtils.FloorToInt(cell.Z));
    }

    /// <summary>Lights the explosive block in <paramref name="cell"/> the way a firestarter strike
    /// does, minus its chance roll; used by the scenario <c>prime</c> op, a spell's prime impact and a spreading fire.
    /// False when the cell holds none.</summary>
    internal bool Prime(Vector3 cell)
    {
        var x = MathUtils.FloorToInt(cell.X);
        var y = MathUtils.FloorToInt(cell.Y);
        var z = MathUtils.FloorToInt(cell.Z);
        IItemUseWorld use = this;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out _) || !use.IsExplosive(x, y, z))
            return false;
        var at = new Vector3(x, y, z);
        if (!use.RemoveCellForPrime(at))
            return false;
        use.SpawnPrimed(at, id);
        use.ScheduleFluidAround(at);
        return true;
    }

    /// <summary>
    /// Runs one item's <see cref="Item.OnUse"/> for <paramref name="player"/> and applies its
    /// outcome: morph the tool instance in place (only when the use took effect) and punch.
    /// Durability, cooldowns and stack spending already happened inside the override, against the
    /// player's own inventory. Returns whether the use took effect.
    /// </summary>
    /// <summary>Whether <paramref name="item"/>'s timed use may begin charging for <paramref name="player"/>
    /// (<see cref="Item.HasUseTarget"/>), asked against that player's own tool, aim and world. Changes nothing.</summary>
    internal bool HasUseTarget(Item item, float maxDistance, PlayerContext player)
    {
        var instance = player.Inventory.SelectedToolInstance;
        _activeToolInstance = instance;
        _activeContext = player;
        try { return item.HasUseTarget(new ItemUseContext(this, maxDistance, instance)); }
        finally
        {
            _activeToolInstance = 0;
            _activeContext = null;
        }
    }

    internal bool DispatchUse(Item item, float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        var instance = inventory.SelectedToolInstance;
        _activeToolInstance = instance;
        _activeContext = player;
        try
        {
            var stack = instance > 0 ? inventory.GetToolStack(instance) : null;
            var result = item.OnUse(new ItemUseContext(this, maxDistance, instance), stack);
            if (result.Applied && result.MorphToId.HasValue && instance > 0)
                inventory.MorphTool(instance, result.MorphToId.Value);
            if (result.Punch)
                LocalPlayer.PunchSwing();
            // Heard by everyone near (a failed attempt too); the using player's own client already played its prediction
            // Each client already sounds the bites and swallows at hand contact. Finishing a meal adds no fourth bite.
            if (result.Sounds && item.UsePose is not (UsePose.Eat or UsePose.Drink) && item.UseSfx is { } sfx)
                _world.Sounds.PlayAt(sfx, player.Eye, player.PlayerId);
            return result.Applied;
        }
        finally
        {
            _activeToolInstance = 0;
            _activeContext = null;
        }
    }

    #region IItemUseWorld
    // One implementation for every Item override: queries read the live managers, effects write
    // them, and the inventory tail runs through the dispatcher's active tool instance.

    double IItemUseWorld.NowSeconds => Now;

    bool IItemUseWorld.IsCreative => ActiveContext.IsCreative;

    float IItemUseWorld.NextUseRoll() => UseRoll();

    bool IItemUseWorld.DefersChance => _clientMode;

    bool IItemUseWorld.RaycastFluidSource(float maxDistance, out Vector3 hit) =>
        ActiveContext.Raycast(maxDistance, _chunkManager, out hit, out _, includeFluids: true);

    bool IItemUseWorld.RaycastSolid(float maxDistance, out Vector3 hit, out Vector3 normal) =>
        ActiveContext.Raycast(maxDistance, _chunkManager, out hit, out normal);

    bool IItemUseWorld.TryGetCell(int x, int y, int z, out ushort id, out byte state) =>
        _chunkManager.TryGetCell(x, y, z, out id, out state);

    ushort IItemUseWorld.GetBlockAt(Vector3 pos) => Edits.BlockIdAt(pos);

    bool IItemUseWorld.ScoopFluidCell(Vector3 pos)
    {
        var changed = _fluidManager.SetCellImmediate(pos, 0, 0, _chunkManager);
        // Scheduled for uniformity with every other edit path; a flow itself never overwrites a
        // leaf, since leaves are not replaceable
        if (!changed) return false;
        _leafDecay.ScheduleAround(pos);
        Edits.RaiseBlockEdited(pos);
        return true;
    }

    bool IItemUseWorld.PourFluidCell(Vector3 pos, ushort fluidId)
    {
        // Only a player's own bucket is told why; a pipe's mouth pours here too, frame after frame
        if (Placer.RefusedByGarden(pos, fluidId, quiet: _activeContext == null)) return false;
        // A bucket bypasses the fluid tick. Pop a loaded named-dependent top through the
        // ordinary authoritative edit path before its lower holder becomes a source. The
        // loaded holder was accepted for replacement, and a support-needing holder cannot
        // be unbreakable, so SetCellImmediate cannot refuse after this top is removed.
        var x = (int)pos.X;
        var y = (int)pos.Y;
        var z = (int)pos.Z;
        if (_chunkManager.TryGetCell(x, y, z, out var holder, out _) && holder != 0
            && _chunkManager.TryGetCell(x, y + 1, z, out var top, out _)
            && top != 0 && BlockType.ById[top]?.SupportBlockId == holder)
            Edits.RemoveBlock(new Vector3(x, y + 1, z), ActiveContext);

        var changed = _fluidManager.SetCellImmediate(pos, fluidId, FluidState.Source, _chunkManager);
        // Scheduled for uniformity with every other edit path; a flow itself never overwrites a
        // leaf, since leaves are not replaceable
        if (!changed) return false;
        _leafDecay.ScheduleAround(pos);
        Edits.RaiseBlockEdited(pos);
        return true;
    }

    bool IItemUseWorld.PlaceBlockAtFace(Vector3 hit, Vector3 normal, ushort blockId, byte state,
        out Vector3 placedCell)
    {
        if (!Placer.PlaceBlockAtFace(hit, normal, blockId, state, ActiveContext.ViewDirection, out placedCell)) return false;
        ActiveContext.Quests?.OnPlaced(blockId);
        if (BlockType.PlaceSfxOf(blockId) is { } placeSfx)
            _world.Sounds.PlayAt(placeSfx, placedCell + new Vector3(0.5f), ActiveContext.PlayerId);
        return true;
    }

    void IItemUseWorld.AfterPlaced(Vector3 pos)
    {
        // As in TryPlaceBlockFromRaycast: a client leaves the fall to the server
        if (_clientMode) return;
        _falling.Disturb(_chunkManager, _fluidManager, (int)pos.X, (int)pos.Y, (int)pos.Z);
    }

    int IItemUseWorld.PileCountFor(ushort blockId, int x, int y, int z, byte state)
    {
        var pile = BlockType.ById[blockId];
        if (pile == null)
            return 0;
        return pile.Renderer switch
        {
            BlockRenderer.BranchPile => BranchPileGenerator.CountWithState(state, pile.StackMax),
            BlockRenderer.SnowLayers => SnowShape.CountWithState(x, y, z, state, pile.StackMax),
            _ => PebbleGenerator.CountWithState(x, z, state, pile.StackMax),
        };
    }

    int IItemUseWorld.IngotCountAt(int x, int y, int z) => _world.Stations.IngotPiles.CountAt(x, y, z);

    bool IItemUseWorld.AddIngotToPile(Vector3 cell, ushort itemId) =>
        _clientMode && Simulation.Ingots.IngotPileManager.IsIngot(itemId)
        || _world.Stations.IngotPiles.TryAdd(_chunkManager, (int)cell.X, (int)cell.Y, (int)cell.Z, itemId);

    bool IItemUseWorld.SetPileCount(Vector3 pos, byte count)
    {
        var chunk = _chunkManager.ChunkAt((int)pos.X, (int)pos.Y, (int)pos.Z);
        var changed = chunk != null && chunk.SetStateAt(pos, count, _chunkManager);
        if (changed) Edits.RaiseBlockEdited(pos);
        return changed;
    }

    int IItemUseWorld.PileSecondaryFor(ushort blockId, int x, int y, int z, byte state)
    {
        var pile = BlockType.ById[blockId];
        return pile is not { Renderer: BlockRenderer.Pebbles, HasPileSecondary: true }
            ? 0
            : PebbleGenerator.ObsidianCountWithState(x, z, state, pile.StackMax);
    }

    bool IItemUseWorld.SetPileComposition(Vector3 pos, ushort blockId, int total, int secondary)
    {
        var chunk = _chunkManager.ChunkAt((int)pos.X, (int)pos.Y, (int)pos.Z);
        if (chunk == null)
            return false;
        var state = BlockType.ById[blockId]?.Renderer == BlockRenderer.Pebbles
            ? PebbleGenerator.StateFor(total, secondary)
            : (byte)total;
        var changed = chunk.SetStateAt(pos, state, _chunkManager);
        if (changed) Edits.RaiseBlockEdited(pos);
        return changed;
    }

    void IItemUseWorld.UnmarkPlayerPlaced(int x, int y, int z) =>
        _chunkManager.UnmarkPlayerPlaced(x, y, z);

    void IItemUseWorld.SpawnLoot(ushort blockId, Vector3 pos) =>
        _dropManager.SpawnLoot(blockId, pos);

    bool IItemUseWorld.IsCampfireLit(int x, int y, int z) => _campfires.IsLit(x, y, z);

    bool IItemUseWorld.IgniteCampfire(int x, int y, int z) => Kindled(_campfires.Ignite(x, y, z), x, y, z);

    bool IItemUseWorld.BurnsBlock(ushort id) => BlockType.BurnById[id] != null;

    bool IItemUseWorld.CanStrikeFire(int x, int y, int z) =>
        !_world.Fires.IsBurning(x, y, z) && !_world.FireHost.Protects(x, y, z)
        // A structure is lit (CanIgniteKiln) or left alone: a lit kiln struck again never burns
        && !(_chunkManager.TryGetCell(x, y, z, out var id, out _) && Multiblock.IsMultiblockCell(id));

    bool IItemUseWorld.StrikeFire(int x, int y, int z, Vector3 normal) => Kindled(
        _world.Fires.Strike(_chunkManager, _world.FireHost, x, y, z, Simulation.Fire.FireRules.FaceOf(normal), Random.Shared), x, y, z);

    // A fire that caught whooshes for everyone near, the striker included: whether it caught is the authoritative
    // side's roll, so a client never plays it for itself
    private bool Kindled(bool lit, int x, int y, int z)
    {
        if (lit && !_clientMode) _world.Sounds.PlayAt(SfxLibrary.IgniteGroup, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
        return lit;
    }

    // The other end of Kindled: the same authoritative roll, so a client never plays it for itself either
    void IItemUseWorld.StrikeFizzled(int x, int y, int z)
    {
        if (!_clientMode) _world.Sounds.PlayAt(SfxLibrary.IgniteFailGroup, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
    }

    bool IItemUseWorld.CanIgniteKiln(int x, int y, int z) =>
        Interactions.TryTrackKilnAt(x, y, z, out var anchor) && _kilns.CanIgnite(anchor)
        || Interactions.TryTrackBloomeryAt(x, y, z, out var bloomery) && _world.Stations.Smithing.Bloomeries.CanIgnite(bloomery)
        || Interactions.CokeOvens.TryTrackAt(x, y, z, out var oven) && _world.Stations.Smithing.CokeOvens.CanIgnite(oven)
        || _world.Stations.CharcoalPiles.CanIgnite(_chunkManager, (x, y, z));

    bool IItemUseWorld.IgniteKiln(int x, int y, int z) =>
        Kindled(Interactions.TryTrackKilnAt(x, y, z, out var anchor) && _kilns.Ignite(anchor)
            || Interactions.TryTrackBloomeryAt(x, y, z, out var bloomery) && _world.Stations.Smithing.Bloomeries.Ignite(bloomery)
            || Interactions.CokeOvens.TryTrackAt(x, y, z, out var oven) && _world.Stations.Smithing.CokeOvens.Ignite(oven)
            || _world.Stations.CharcoalPiles.Ignite(_chunkManager, (x, y, z)),
            x, y, z);

    bool IItemUseWorld.IsExplosive(int x, int y, int z) =>
        _chunkManager.TryGetCell(x, y, z, out var id, out _) && _explosions.ChargeAt(id, new Vector3(x, y, z)) != null;

    bool IItemUseWorld.IsCellSubmerged(int x, int y, int z) =>
        BlastCrater.IsSubmerged(_chunkManager, x, y, z);

    bool IItemUseWorld.RemoveCellForPrime(Vector3 cell)
    {
        var removed = _chunkManager.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)?.RemoveBlockAt(cell, _chunkManager) == true;
        // Scheduled for uniformity with every other edit path
        if (!removed) return false;
        _leafDecay.ScheduleAround(cell);
        Edits.RaiseBlockEdited(cell);
        return true;
    }

    void IItemUseWorld.SpawnPrimed(Vector3 cell, ushort blockId)
    {
        // A client burns no fuse: the removed cell was forwarded, and anything the server
        // makes of it arrives in its broadcast. A local fuse would blow a crater only this
        // client sees.
        if (_clientMode) return;
        _explosions.Prime(cell, blockId, owner: _activeContext?.Health);
    }

    void IItemUseWorld.ScheduleFluidAround(Vector3 cell) => _fluidManager.ScheduleAround(cell);

    bool IItemUseWorld.ToolReady() =>
        _activeToolInstance > 0 && ActiveInventory.ToolReadyAt(_activeToolInstance, Now);

    void IItemUseWorld.MarkToolUsed(float delaySeconds)
    {
        if (_activeToolInstance > 0)
            ActiveInventory.MarkToolUsed(_activeToolInstance, Now, delaySeconds);
    }

    bool IItemUseWorld.DamageTool(int amount)
    {
        if (_activeToolInstance <= 0) return false;
        var inventory = ActiveInventory;
        var itemId = inventory.ToolItemId(_activeToolInstance);
        var slot = inventory.SlotOfTool(_activeToolInstance);
        if (!inventory.DamageTool(_activeToolInstance, amount)) return false;
        ToolBroke(itemId, slot);
        return true;
    }

    bool IItemUseWorld.Heal(int amount)
    {
        // The pool belongs to the player the use runs for: this world's own in singleplayer and
        // on a client (predicted, then the server's status confirms), the sending ServerPlayer's
        // on a server, found through the dispatching context
        if (!_serverMode)
            return _health.HealFromItem(amount);
        if (ActiveServerPlayer() is not { } serverPlayer || !serverPlayer.Status.HealFromItem(amount)) return false;
        serverPlayer.StatusDirty = true;
        return true;
    }

    bool IItemUseWorld.CanHeal => _serverMode ? ActiveServerPlayer()?.Status.CanHeal == true : _health.CanHeal;

    // The server's player the dispatching context belongs to
    private ServerPlayer? ActiveServerPlayer()
    {
        var context = _activeContext;
        if (context == null) return null;
        foreach (var serverPlayer in ServerPlayers)
            if (ReferenceEquals(serverPlayer.Context, context)) return serverPlayer;
        return null;
    }

    bool IItemUseWorld.RestoreMana(float share)
    {
        // Same ownership as Heal: this world's own pool in singleplayer and (predicted) on a client,
        // the sending ServerPlayer's on a server
        if (!_serverMode)
            return _health.Mana.TryRestore(share);
        var context = _activeContext;
        if (context == null) return false;
        foreach (var serverPlayer in ServerPlayers)
        {
            if (!ReferenceEquals(serverPlayer.Context, context)) continue;
            if (!serverPlayer.Status.Mana.TryRestore(share)) return false;
            serverPlayer.StatusDirty = true;
            return true;
        }
        return false;
    }

    bool IItemUseWorld.Drink(DrinkProfile drink)
    {
        // Same ownership as Heal, but an effect is only ever put on by the authoritative side
        var server = _serverMode ? ActiveServerPlayer() : null;
        if (_serverMode && server == null) return false;
        var health = server?.Status ?? _health;
        var immune = server?.IsImmune ?? Camera.IsImmune;
        var effect = StatusEffectRegistry.Require(drink.Effect);
        if (immune || health.IsDead || health.Effects.IsActive(effect)) return false;
        if (_clientMode) return true;
        if (!StatusEffects.Apply(health, immune, drink.Effect, drink.Seconds / effect.DurationSeconds)) return false;
        if (server != null) server.StatusDirty = true;
        return true;
    }

    int IItemUseWorld.VesselMl(byte material) =>
        ActiveInventory.GetToolStack(_activeToolInstance)?.Get<CrucibleComponent>().MoltenOf(material) ?? 0;

    void IItemUseWorld.DrainVessel(byte material, int ml)
    {
        if (ActiveInventory.GetToolStack(_activeToolInstance) is not { } stack) return;
        stack.Set(stack.Get<CrucibleComponent>().With(material, -ml, 0));
        LiquidVessels.SettleEmpty(ActiveInventory, stack);
    }

    bool IItemUseWorld.Grow(Vector3 cell)
    {
        var (x, y, z) = cell.BlockCell();
        // A growing crop (a harvest it has not reached the ripe stage of) takes a few stages toward ripe through the state
        // write's edit path; the server's write reaches every client, a client's own is its prediction. The aim ray passes
        // through a crop's thin model onto the soil under it, so the cell above the aimed one counts too
        if (TryGrowCrop(x, y, z) is { } crop) return crop;
        if (TryGrowCrop(x, y + 1, z) is { } cropAbove) return cropAbove;

        // The aimed cell names the species (its wood or leaves); the growth writer then finds
        // the tree's root (up the wood's parent chain, or down that column) and grows it, or
        // plants a sapling when there is none
        if (TreeSpeciesRegistry.ForBlock(Edits.BlockIdAt(cell)) is not { } species) return false;
        return _world.Trees.TryGrowTree(species.Name, (int)cell.X, (int)cell.Y, (int)cell.Z,
            SimulationConfig.AshGrowthPulses).Succeeded;
    }

    // Null when the cell holds no harvestable plant; else whether it grew (false on a ripe one)
    private bool? TryGrowCrop(int x, int y, int z)
    {
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out var state) || BlockType.ById[id]?.Harvest is not { } harvest)
            return null;
        if (harvest.IsRipe(state)) return false;
        Interactions.WriteCellState(new Vector3(x, y, z), harvest.Advance(state, FarmingConfig.AshCropStages));
        return true;
    }

    bool IItemUseWorld.Till(Vector3 cell)
    {
        int x = (int)cell.X, z = (int)cell.Z;
        var y = Tilling.SoilY(_chunkManager, x, (int)cell.Y, z);
        cell.Y = y;
        var tilled = Tilling.TilledId(_chunkManager, x, y, z, out var clearAbove);
        if (tilled == 0) return false;
        // The tall grass on top goes the way a break takes it (its loot, its own dependents), so the soil is bare
        if (clearAbove) Edits.RemoveBlock(cell + Vector3.UnitY, ActiveContext);
        var chunk = _chunkManager.ChunkAt(x, y, z);
        if (chunk == null || chunk.ReplaceBlockAt(cell, tilled) == 0) return false;
        // The stage write remeshes the cell and its borders; farmland starts wet or dry by the water already near it
        chunk.SetStateAt(cell, Tilling.TilledStage(_chunkManager, tilled, x, y, z), _chunkManager);
        _fluidManager.ScheduleAround(cell);
        _leafDecay.ScheduleAround(cell);
        Edits.RaiseBlockEdited(cell);
        return true;
    }

    bool IItemUseWorld.PlantTree(string species, Vector3 hit, Vector3 normal)
    {
        if (TreeSpeciesRegistry.TryGet(species) is null) return false;
        // The ground cell: the aimed cell itself when it was hit from above, else the cell
        // across the face (the writer plants on its ground when the column holds no tree)
        var ground = normal.Y > 0.5f ? hit : hit + normal;
        // A spell plants too, with no player's use behind it
        if (Placer.RefusedByGarden(ground + Vector3.UnitY, BlockType.Air, quiet: _activeContext == null)) return false;
        var result = _world.Trees.TryGrowTree(species, (int)ground.X, (int)ground.Y, (int)ground.Z, steps: 0);
        return result.Status == TreeGrowthStatus.Planted;
    }

    bool IItemUseWorld.SummonBoss(string entity, Vector3? cell)
    {
        var eye = ActiveContext.Eye;
        var at = cell ?? new Vector3(MathF.Floor(eye.X), MathF.Floor(eye.Y), MathF.Floor(eye.Z));
        if (Placer.RefusedByGarden(at + Vector3.UnitY, BlockType.Air)) return false;
        return _clientMode ? _world.Director.CanSummonBoss(entity, at) : _world.Director.SummonBoss(entity, at);
    }

    bool IItemUseWorld.PlaceEntity(string entity, Vector3 hit, Vector3 normal) =>
        _clientMode
            ? _world.Dummies.Knows(entity) && _world.Dummies.CanPlace(hit, normal, out _)
            : _world.Dummies.TryPlace(entity, hit, normal, ActiveContext.Eye);

    bool IItemUseWorld.MarkPlace(MapPlace place, ushort mapItem) =>
        // A client holds no seed to search worldgen with: it predicts the read, and the server's toasts and inventory
        // snapshot bring the mark and the spent map, or the refusal
        _clientMode || Maps.Start(ActiveContext, place, mapItem);

    bool IItemUseWorld.DiscoverWaystone(in WaystoneScrollComponent target) => Scrolls.TryRead(ActiveContext, target);

    void IItemUseWorld.PutInHand(ushort itemId)
    {
        // With no room left it falls at the player's feet; a client leaves that to its server
        if (!ActiveInventory.AddToHand(itemId) && !_clientMode) _world.DropSpawner.SpawnAt(itemId, ActiveContext.Eye);
    }

    void IItemUseWorld.ConsumeSelected()
    {
        var inventory = ActiveInventory;
        if (_activeToolInstance > 0)
            inventory.RemoveTool(_activeToolInstance);
        else
            inventory.ConsumeSelected();
    }
    #endregion

    // A tool that ran out of durability shatters: chips of its sprite's color burst off the hand
    // and its hotbar slot flashes (cosmetic: a server draws nothing)
    private void ToolBroke(ushort itemId, int slot)
    {
        if (_serverMode) return;
        _world.Sounds.Play(SfxLibrary.ToolBreakGroup);
        if (slot >= 0) _hotbarPops.Flash(slot);
        if (itemId == 0 || ItemRegistry.TryGet(itemId) is not { } item) return;
        var hand = Player.GetHandAnchorMatrix(Camera.Position, Camera.PlayerYaw,
            PlayerModel.FirstPersonBodyBack * (1f - Camera.ShoulderBlend), Camera.Pitch).Translation;
        _debris.Spark(hand, ToolShatter.ColorOf(item, JuiceConfig.ToolShatterFallbackColor),
            0.12f, JuiceConfig.ToolShatterCount, JuiceConfig.ToolShatterSpeed,
            JuiceConfig.ToolShatterSize);
    }
}
