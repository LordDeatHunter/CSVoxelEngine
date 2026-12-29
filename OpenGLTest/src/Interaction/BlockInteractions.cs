using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Farming;
using VoxelEngine.Interaction.Stations;
using VoxelEngine.Interaction.Upgrades;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.Player;
using VoxelEngine.Quests;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Leatherwork;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Interaction;

/// <summary>
/// The block right-clicks that run before an item's own use: cooking on and collecting from a lit
/// campfire, feeding and spinning a quern, tending a kiln (crucible, melt charge, fuel), pouring
/// into and collecting from a cast mold, opening or shutting a door or trapdoor, and claiming a
/// spell table's click. Owned by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class BlockInteractions
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly DropManager _dropManager;
    private readonly CampfireManager _campfires;
    private readonly QuernManager _querns;
    private readonly KilnManager _kilns;
    private readonly CastingManager _casting;
    private readonly FluidManager _fluidManager;
    private readonly LeafDecayManager _leafDecay;

    private BlockEditor Edits => _world.Edits;

    internal BlockInteractions(World world, ChunkManager chunkManager, DropManager dropManager,
        CampfireManager campfires, QuernManager querns, KilnManager kilns, CastingManager casting,
        FluidManager fluidManager, LeafDecayManager leafDecay)
    {
        _world = world;
        _chunkManager = chunkManager;
        _dropManager = dropManager;
        _campfires = campfires;
        _querns = querns;
        _kilns = kilns;
        _casting = casting;
        _fluidManager = fluidManager;
        _leafDecay = leafDecay;
        Smeltery = new SmelteryInteractions(world, chunkManager, kilns, casting);
        Ladle = new MetalLadle(world, kilns);
        Quench = new QuenchInteraction(world, chunkManager);
        Upgrades = new StationUpgradeInteraction(world, chunkManager, WriteCellState);
        Fittings = new StationFittingInteraction(world, chunkManager, kilns, () => Edits);
        CokeOvens = new CokeOvenInteraction(world, chunkManager, GiveAll);
        TakeOut = new StationTakeOut(world, chunkManager);
        SideConfig = new SideConfigInteraction(world, chunkManager, WriteCellState);
        Arcana = new ArcanaWorksInteraction(world, chunkManager);
        ChestUpgrades = new ChestUpgradeInteraction(world, chunkManager, this);
        StageWork = new StageWorkInteraction(world, chunkManager, WriteCellState, Give);
        Bells = new BellInteraction(world, chunkManager, WriteCellState);
        Harvest = new CropHarvest(chunkManager, dropManager, WriteCellState, world.IsClientMode,
            (at, exceptPlayerId) => world.Sounds.PlayAt(SfxLibrary.HarvestGroup, at + new Vector3(0.5f), exceptPlayerId));
    }

    /// <summary>Ringing a bell by hand.</summary>
    internal BellInteraction Bells { get; }

    /// <summary>Picking ripe crops and cotton by hand or with a scythe.</summary>
    internal CropHarvest Harvest { get; }

    /// <summary>A chest upgrade kit on a chest.</summary>
    internal ChestUpgradeInteraction ChestUpgrades { get; }

    /// <summary>Working a staged block by hand: cutting a cheese.</summary>
    internal StageWorkInteraction StageWork { get; }

    /// <summary>The wrench's side configuration of pipes and machines.</summary>
    internal SideConfigInteraction SideConfig { get; }

    /// <summary>The alembics' and orb tables' clicks and a partial orb's venting.</summary>
    internal ArcanaWorksInteraction Arcana { get; }

    /// <summary>Quenching a hot forged part in water.</summary>
    internal QuenchInteraction Quench { get; }

    /// <summary>Setting and taking back a crafting station's upgrades (a saw on a workbench).</summary>
    internal StationUpgradeInteraction Upgrades { get; }

    /// <summary>Building a structure by hand and fitting the found parts the furnaces need.</summary>
    internal StationFittingInteraction Fittings { get; }

    /// <summary>Loading, feeding, emptying and tapping a coke oven.</summary>
    internal CokeOvenInteraction CokeOvens { get; }

    /// <summary>The crouched click that takes a station's inputs back out.</summary>
    internal StationTakeOut TakeOut { get; }

    /// <summary>The smeltery's metal list and faucet clicks.</summary>
    internal SmelteryInteractions Smeltery { get; }

    /// <summary>Filling a held vessel with a furnace's molten metal.</summary>
    internal MetalLadle Ladle { get; }

    internal bool TryCookOrCollect(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var hx = (int)hit.X;
        var hy = (int)hit.Y;
        var hz = (int)hit.Z;
        if (!_chunkManager.TryGetCell(hx, hy, hz, out var hitId, out _)) return false;
        if (BlockType.ById[hitId]?.Renderer != BlockRenderer.BranchPile) return false;
        if (!_campfires.IsLit(hx, hy, hz)) return false;

        var selected = inventory.SelectedBlockId;
        if (selected != 0 && inventory.SelectedCount > 0
            && ContentRegistry.CookRecipeForInput(selected) != null
            && _campfires.TryPlaceFood(hx, hy, hz, selected))
        {
            SoundInsert(inventory.HeldItem, new Vector3(hx, hy, hz), player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }

        var finished = _campfires.CollectFinished(hx, hy, hz);
        if (finished.Count == 0) return selected != 0 && ContentRegistry.CookRecipeForInput(selected) != null;
        GiveAll(inventory, finished, new Vector3(hx, hy, hz));
        return true;
    }

    /// <summary>
    /// Right-click on a crucible or bucket standing on the ground: lifts the vessel, contents and all, straight into the hand (see <see cref="Inventory.AddLifted"/>) whatever
    /// is in hand (a full pool leaves it standing). A client claims the click and leaves the lift to the server.
    /// Records the click in <see cref="VesselMoved"/>.
    /// </summary>
    internal bool TryTakeStandingCrucible(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var cell = hit.BlockCell();
        if (!_chunkManager.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) || !StandingCrucibleManager.IsStand(id))
            return false;
        VesselMoved = true;
        if (_world.IsClientMode) return true;
        var vessel = _world.StandingCrucibles.Peek(cell);
        if (vessel == null || player.Inventory.AddLifted(vessel))
            Edits.RemoveBlock(hit, player, pickedUp: vessel != null);
        return true;
    }

    /// <summary>
    /// Right-click on an ingot pile: takes the ingot laid last into the hand (see <see cref="Inventory.AddToHand"/>), one per click, and clears the block
    /// with the last one. Only with an empty hand or a block in hand (a held ingot adds to the pile instead) unless the
    /// player sneaks, which takes it whatever is held. A full inventory leaves the pile alone. A client claims the click and leaves
    /// the take to the server.
    /// </summary>
    internal bool TryTakeIngot(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var cell = hit.BlockCell();
        if (!_chunkManager.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)
            || BlockType.ById[id]?.Renderer != BlockRenderer.IngotPile)
            return false;
        if (!player.IsSneaking && player.Inventory.HeldItem is not (null or BlockItem)) return false;
        if (_world.IsClientMode) return true;
        if (!_world.IngotPiles.TryTakeLast(cell.X, cell.Y, cell.Z, out var ingot)) return true;
        if (!player.Inventory.AddToHand(ingot))
        {
            _world.IngotPiles.TryAdd(_chunkManager, cell.X, cell.Y, cell.Z, ingot);
            return true;
        }
        if (_world.IngotPiles.CountAt(cell.X, cell.Y, cell.Z) == 0)
            Edits.RemoveBlock(hit, player, pickedUp: true);
        return true;
    }

    /// <summary>
    /// Right-click with a crucible or bucket in hand on the top of a block: stands it there with what it holds
    /// (<see cref="LiquidVessels.MaySetDown"/>: a bucket of liquid only while sneaking). Refused (the click falls through)
    /// against a side or an underside, where the stand cannot go, on a block with a right-click of its own unless
    /// sneaking, and for an empty bucket aimed at a fluid, which it scoops. A client claims the click and leaves the
    /// placing to the server. Records the click in <see cref="VesselMoved"/>.
    /// </summary>
    internal bool TryStandVessel(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (inventory.HeldItem is not { StandsAsId: not 0 } item) return false;
        var stack = inventory.SelectedToolInstance > 0 ? inventory.GetToolStack(inventory.SelectedToolInstance) : null;
        if (stack == null || !LiquidVessels.MaySetDown(stack, player.IsSneaking)
            || !player.Raycast(maxDistance, _chunkManager, out var hit, out var normal) || normal.Y < 0.5f)
            return false;
        if (!player.IsSneaking && AimsAtActivatable(maxDistance, player)) return false;
        if (item.TargetsFluids && AimsAtFluid(maxDistance, player)) return false;
        if (_world.IsClientMode)
        {
            VesselMoved = true;
            return true;
        }
        if (!_world.Placer.PlaceBlockAtFace(hit, normal, item.StandsAsId, 0, player.ViewDirection, out var cell))
            return false;
        VesselMoved = true;
        _world.StandingCrucibles.Place(cell.BlockCell(), stack);
        inventory.RemoveTool(stack.InstanceId);
        return true;
    }

    /// <summary>Whether a click since this was last cleared stood a vessel on the ground or lifted one: the hold that did
    /// it ends there, or its repeat would undo it.</summary>
    internal bool VesselMoved { get; set; }

    private bool AimsAtFluid(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _, includeFluids: true)) return false;
        var (x, y, z) = hit.BlockCell();
        return _chunkManager.TryGetCell(x, y, z, out var id, out _) && BlockType.IsFluid(id);
    }

    /// <summary>A right-click on a clutch engages or disengages it (its state byte's
    /// <see cref="Content.Stations.PowerProfile.ClutchOpenBit"/>, a state write through the edit hooks, so it is saved and
    /// reaches every client as a cell change); the networks rebuild on the next power sweep. A client only claims the click;
    /// its <c>Use</c> intent does the toggle on the server. Claims the click whatever is in hand.</summary>
    internal bool TryToggleClutch(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var cell = hit.BlockCell();
        if (!_chunkManager.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state)
            || BlockType.ById[id]?.Power is not { Kind: Content.Stations.PowerKind.Clutch })
            return false;
        if (_world.IsClientMode) return true;
        WriteCellState(new Vector3(cell.X, cell.Y, cell.Z), (byte)(state ^ Content.Stations.PowerProfile.ClutchOpenBit));
        return true;
    }

    /// <summary>A right-click on a hand crank turns it: its network spins up and runs down again
    /// (<see cref="Simulation.Power.PowerManager.Crank"/>). Claims the click whatever is in hand.</summary>
    internal bool TryTurnCrank(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var cell = ((int)hit.X, (int)hit.Y, (int)hit.Z);
        if (!_chunkManager.TryGetCell(cell.Item1, cell.Item2, cell.Item3, out var id, out _)
            || BlockType.ById[id]?.Power is not { Kind: Content.Stations.PowerKind.Crank })
            return false;
        _world.Power.Crank(_chunkManager, cell);
        return true;
    }

    /// <summary>
    /// Right-click on a stamp mill or a sawmill (<see cref="Simulation.Power.MachineManager"/>): holding an input it would
    /// take beside what it holds (more of its input, or another part of a mix) puts as much of the stack in as fits,
    /// anything else takes every stack it holds back out. A client only claims the click; its <c>Use</c> intent does the
    /// work on the server.
    /// </summary>
    internal bool TryMachineInteract(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var cell = MachineManager.AnchorOf(_chunkManager, ((int)hit.X, (int)hit.Y, (int)hit.Z));
        var kind = MachineManager.KindAt(_chunkManager, cell);
        if (!MachineKinds.HoldsInput(kind)) return false;
        if (_world.IsClientMode) return true;
        var inventory = player.Inventory;
        var selected = inventory.SelectedBlockId;
        if (selected != 0 && inventory.SelectedCount > 0 && _world.Machines.Takes(cell, kind, selected))
        {
            var taken = _world.Machines.TryInsert(cell, kind, selected, inventory.SelectedCount);
            if (taken > 0) SoundInsert(inventory.HeldItem, new Vector3(cell.Item1, cell.Item2, cell.Item3), null);
            if (!player.IsCreative)
                for (var i = 0; i < taken; i++) inventory.ConsumeSelected();
            return true;
        }
        if (!_world.Machines.TryTake(cell, out var held)) return true;
        foreach (var (inputId, count) in held)
            _dropManager.Spawn(inputId, new Vector3(cell.Item1, cell.Item2 + 1, cell.Item3),
                count - inventory.AddUpTo(inputId, count));
        return true;
    }

    /// <summary>
    /// Right-click on a quern, a spinning wheel or a loom: holding a crushable inserts one unit into an empty quern, holding a part of a mix only a
    /// stamp mill works (black powder's saltpeter, sulfur or charcoal) is refused with a word to the player and leaves the
    /// quern be, and anything else spins the plate through one full rotation (a quern already turning swallows the click).
    /// A spinning wheel and a loom take as many of their material from the hand as they still need for one unit.
    /// Returns whether one of the three was aimed at.
    /// </summary>
    internal bool TryQuernInteract(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var hx = (int)hit.X;
        var hy = (int)hit.Y;
        var hz = (int)hit.Z;
        if (!_chunkManager.TryGetCell(hx, hy, hz, out var hitId, out _)) return false;
        if (BlockType.ById[hitId]?.HandStation is not { } kind) return false;

        if (_querns.IsSpinning(hx, hy, hz)) return true;

        var selected = inventory.SelectedBlockId;
        if (kind == HandStationKind.Grind && selected != 0 && inventory.SelectedCount > 0
            && ContentRegistry.CrushRecipeForInput(selected) == null
            && ContentRegistry.IsMachineCrushIngredient(selected))
        {
            // Only the player's own screen hears of it: a server replaying the click has no one to tell
            if (player.Camera != null) _world.Toast.Show(QuernRefusal(selected));
            return true;
        }
        _querns.Ensure(hx, hy, hz, kind);
        var held = inventory.HeldItem;
        var put = false;
        while (selected != 0 && inventory.SelectedCount > 0 && inventory.SelectedBlockId == selected
               && _querns.TryInsert(hx, hy, hz, selected))
        {
            put = true;
            if (!player.IsCreative)
                SpendStationInput(inventory);
        }
        if (put)
        {
            SoundInsert(held, new Vector3(hx, hy, hz), player);
            return true;
        }

        _querns.StartSpin(hx, hy, hz);
        return true;
    }

    /// <summary>What a quern says to a part of a mix it cannot work: that a stamp mill works it, and into what.</summary>
    internal static string QuernRefusal(ushort id)
    {
        var mix = ContentRegistry.CrushRecipes.First(r => r.MachineOnly && r.Ingredients.Any(i => i.Id == id));
        return $"A quern cannot mix {Inventory.DisplayName(id)}: {Inventory.DisplayName(mix.ResultId)} is stamped in a stamp mill";
    }

    /// <summary>
    /// Resolves the kiln structure a cell belongs to and makes sure it is tracked, so any of its
    /// cells answers for the whole. False when the cell is not part of a kiln.
    /// </summary>
    internal bool TryTrackKilnAt(int x, int y, int z, out Vector3 anchor)
    {
        anchor = Vector3.Zero;
        if (!Multiblock.TryResolveAnchor(_chunkManager, x, y, z, out var resolved, out var facing, out var anchorType)
            && !TryStoveAt(x, y, z, out resolved, out facing, out anchorType))
            return false;
        if (anchorType is not { Kiln: not null }) return false;

        _kilns.Ensure(resolved, facing, anchorType.Id);
        anchor = resolved;
        return true;
    }

    // A kiln that is no multiblock (the one-cell stove) answers for itself, facing the way its state says
    private bool TryStoveAt(int x, int y, int z, out Vector3 anchor, out int facing, out BlockType? type)
    {
        anchor = new Vector3(x, y, z);
        facing = 0;
        type = null;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out var state)
            || BlockType.ById[id] is not { Kiln: not null, Multiblock: null } stove)
            return false;
        facing = state & 3;
        type = stove;
        return true;
    }

    /// <summary>
    /// Right-click on a kiln: an empty hand collects the bake chamber's finished units or else lifts the crucible out
    /// of the hearth (contents and all), a crucible in hand stands one in, a bake input (recipes/bake) loads the bake
    /// chamber (a burnable one such as coal only while sneaking), anything with a melt recipe is charged into the
    /// crucible already standing there, fuel goes into the hearth (up to
    /// <see cref="KilnProfile.FuelCap"/> units of one kind), a firestarter is passed through to
    /// its own <see cref="Item.OnUse"/> so it can strike (an ember shard, fuel and fire starter in one, unless
    /// <see cref="LoadsAsFuel"/>), and a block in hand it does not take falls through
    /// unclaimed (to a smeltery's metal list; the chain spends it there, never placing it against the structure). Any
    /// other click on a kiln is spent. Returns whether the
    /// click belonged to the kiln.
    /// </summary>
    internal bool TryKilnInteract(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var hx = (int)hit.X;
        var hy = (int)hit.Y;
        var hz = (int)hit.Z;
        if (!_chunkManager.TryGetCell(hx, hy, hz, out var hitId, out _)) return false;
        if (!Multiblock.IsMultiblockCell(hitId)) return false;
        if (!TryTrackKilnAt(hx, hy, hz, out var anchor)) return false;

        // A vessel in hand takes the molten metal standing in it, before a crucible is stood in or a bucket heated
        if (Ladle.TryAtFurnace(anchor, player)) return true;
        var held = inventory.HeldItem;

        switch (held)
        {
            // The firestarter lights the kiln from its own OnUse, which also spends its durability
            case { UseAction: ItemUseAction.IgniteCampfire } when !LoadsAsFuel(anchor, held, player):
                return false;
            // An empty hand collects what the bake chamber finished, else lifts the crucible out; a full tools pool
            // puts it straight back
            case null:
            {
                var baked = new List<ushort>();
                if (_kilns.TryCollectBake(anchor, baked) || _kilns.TryCollectCarburized(anchor, baked))
                {
                    GiveAll(inventory, baked, anchor);
                    return true;
                }
                // A smeltery holds no crucible: its empty-hand click opens the metal list instead
                if (_kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)?.Profile.IsVessel == true) return false;
                if (!_kilns.TryTakeCrucible(anchor, out var takenId, out var takenContents)) return true;
                // Only molten metal leaves in the vessel: the unmelted charge drops at the kiln as its pieces
                var unmelted = new List<ushort>();
                var molten = CrucibleCharge.TakeUnmelted(takenContents, unmelted);
                if (CrucibleInventory.Add(inventory, takenId, molten) == null)
                {
                    _kilns.TryPlaceCrucible(anchor, takenId, takenContents);
                    return true;
                }
                if (!_world.IsClientMode)
                    _dropManager.SpawnAll(unmelted, anchor);
                return true;
            }
            // A crucible in hand stands in the hearth, carrying whatever that instance held
            case CrucibleItem crucible:
            {
                var instance = inventory.SelectedToolInstance;
                var stack = instance > 0 ? inventory.GetToolStack(instance) : null;
                if (stack != null && _kilns.TryPlaceCrucible(anchor, crucible.Id, stack.Get<CrucibleComponent>()))
                {
                    SoundInsert(crucible, new Vector3(hx, hy, hz), player);
                    inventory.RemoveTool(instance);
                }
                return true;
            }
        }

        // A smeltery's carburizer takes its part, then iron blooms and coke
        if (Fittings.TryFitCarburizer(anchor, held, player)) return true;
        if (_kilns.TryLoadCarburize(anchor, held.Id))
        {
            SoundInsert(held, new Vector3(hx, hy, hz), player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }

        // Ore (or anything else that melts) charges the crucible standing inside before the bake chamber or hearth sees it
        if (ContentRegistry.MeltRecipeForInput(held.Id) != null && _kilns.TryInsertMelt(anchor, held.Id))
        {
            SoundInsert(held, new Vector3(hx, hy, hz), player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }

        // A bake input goes into the bake chamber; one that
        // also burns (coal) only while sneaking, so a plain click still feeds the hearth. Cold metal goes in to heat
        if (KilnBakeChamber.RecipeFor(held.Id) != null && (player.IsSneaking || held.FuelSeconds <= 0f)
            && _kilns.TryLoadBake(anchor, held.Id))
        {
            SoundInsert(held, new Vector3(hx, hy, hz), player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }

        // A boiler takes a bucket of the liquid it burns into its tank, whole or not at all
        if (held.LiquidId != 0 && _kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is { } hearth
            && hearth.Profile.LiquidId == held.LiquidId)
        {
            if (hearth.Profile.LiquidCapMl - hearth.LiquidMl < held.LiquidMl)
            {
                if (player.Camera != null) _world.Toast.Show("The tank has no room for a whole bucket");
                return true;
            }
            _kilns.AddLiquid(anchor, held.LiquidId, held.LiquidMl);
            SoundInsert(held, new Vector3(hx, hy, hz), player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }

        if (held is not { FuelSeconds: > 0f } || !_kilns.TryAddFuel(anchor, held))
        {
            // Only the player's own screen hears of it: a server replaying the click has no one to tell
            if (player.Camera != null && ContentRegistry.MeltRecipeForInput(inventory.SelectedBlockId) is { } melt
                && _kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is { } kiln)
                _world.Toast.Show(MeltRefusal.Text(kiln, melt, held.Id));
            return held is not BlockItem;
        }
        SoundInsert(held, new Vector3(hx, hy, hz), player);
        if (!player.IsCreative)
            SpendStationInput(inventory);

        return true;
    }

    /// <summary>
    /// Whether a click with a fire starter that also burns (an ember shard) feeds the kiln at <paramref name="anchor"/>
    /// instead of striking it: crouched always, else only a cold, empty hearth, which has nothing to light yet. A plain
    /// click never feeds a lit kiln, so holding the button past the strike cannot burn up the rest of the stack.
    /// </summary>
    private bool LoadsAsFuel(Vector3 anchor, Item igniter, PlayerContext player)
    {
        if (igniter.FuelSeconds <= 0f) return false;
        if (player.IsSneaking) return true;
        return _kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is { Lit: false, Fuel: 0 };
    }

    /// <summary>
    /// Resolves the bloomery structure a cell belongs to and makes sure it is tracked, so any of its cells answers
    /// for the whole. False when the cell is not part of a bloomery.
    /// </summary>
    internal bool TryTrackBloomeryAt(int x, int y, int z, out Vector3 anchor)
    {
        anchor = Vector3.Zero;
        if (!Multiblock.TryResolveAnchor(_chunkManager, x, y, z, out var resolved, out var facing, out var anchorType)
            || anchorType is not { Bloomery: not null })
            return false;

        _world.Smithing.Bloomeries.Ensure(resolved, facing, anchorType.Id);
        anchor = resolved;
        return true;
    }

    /// <summary>
    /// Right-click on a bloomery: an empty hand collects what a finished run left (blooms, then slag; whatever does
    /// not fit the inventory drops), the profile's ore, cold metal to heat and any fuel are loaded one unit at a time, a firestarter is
    /// passed through to its own <see cref="Item.OnUse"/> so it can strike, and a block in hand it does not take falls
    /// through unclaimed (the chain spends it, never placing it against the structure). Any other click on a bloomery
    /// is spent. Returns whether the click belonged
    /// to the bloomery.
    /// </summary>
    internal bool TryBloomeryInteract(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var hx = (int)hit.X;
        var hy = (int)hit.Y;
        var hz = (int)hit.Z;
        if (!_chunkManager.TryGetCell(hx, hy, hz, out var hitId, out _)) return false;
        if (!Multiblock.IsMultiblockCell(hitId)) return false;
        if (!TryTrackBloomeryAt(hx, hy, hz, out var anchor)) return false;

        var bloomeries = _world.Smithing.Bloomeries;
        var held = inventory.HeldItem;
        switch (held)
        {
            // The firestarter lights it from its own OnUse, which also spends its durability
            case { UseAction: ItemUseAction.IgniteCampfire }:
                return false;
            // An empty hand collects the run's output
            case null:
            {
                var output = new List<ushort>();
                if (!bloomeries.TryCollect(anchor, output) & !bloomeries.TryCollectHeated(anchor, output)) return true;
                GiveAll(inventory, output, anchor);
                return true;
            }
        }

        if (bloomeries.TryAddOre(anchor, held.Id) || bloomeries.TryAddMetal(anchor, held.Id) || (held.FuelSeconds > 0f && bloomeries.TryAddFuel(anchor, held)))
        {
            SoundInsert(held, new Vector3(hx, hy, hz), player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }
        return held is not BlockItem;
    }

    /// <summary>
    /// Right-click on a work station (an anvil, a fleshing beam, a leather table, a potter's table), which holds a stack
    /// of one input (<see cref="WorkStationManager"/>): an input of the station's recipes in hand stacks one more, a result of a pool station's
    /// recipes goes back into its pool at its cost (a raw mold on a potter's table, <see cref="WorkStationManager.TryReclaim"/>;
    /// one the full pool refuses is still claimed, so it never places on the table), and anything else (an empty hand or
    /// any other item) takes one of the stack back (a crouched click all of it, <see cref="StationTakeOut"/>). On a
    /// bare-handed station (<see cref="WorkStationProfile.BareHanded"/>) only the crouched click takes any back, and any
    /// other item falls through. The station's tool never claims the click here (it opens the recipe list,
    /// <see cref="TryOpenWorkList"/>, and works the recipe with the left button, <see cref="WorkStationHit"/>), and on an
    /// empty station the click falls through unclaimed (a held block is spent there by the chain, never placed against
    /// the station; <see cref="BlockActivation"/>). Returns whether the click belonged to the station.
    /// </summary>
    internal bool TryWorkStationInteract(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        var held = inventory.HeldItem;
        if (!TryAimedWorkStation(maxDistance, player, out var cell, out var profile)
            || Mining.IsStationTool(held, profile))
            return false;

        var stations = _world.Smithing.WorkStations;
        // A first input or a second one (a chain piece's lining) stacks; what does not fit takes nothing back
        var input = held != null && (ContentRegistry.IsWorkInput(profile.Recipes, held.Id)
                                     || ContentRegistry.IsWorkExtra(profile.Recipes, 0, held.Id));
        if (input && stations.TryStack(cell, held!.Id))
        {
            SoundInsert(held, cell, player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }
        if (held != null && profile.Pool && ContentRegistry.WorkRecipeForResult(held.Id)?.Station == profile.Recipes)
        {
            if (!stations.TryReclaim(cell, held.Id)) return true;
            SoundInsert(held, cell, player);
            if (!player.IsCreative)
                SpendStationInput(inventory);
            return true;
        }
        // Cold metal is refused with a word, and takes nothing back either
        if (held != null && ContentRegistry.IsWorkInput(profile.Recipes, HotMetals.HotOf(held.Id)) && HotMetals.CanHeat(held.Id))
        {
            if (player.Camera != null) _world.Toast.Show("Too cold to hammer: heat it in a lit kiln, alloy furnace or bloomery");
            return true;
        }
        // An input that does not stack (a full stack, another input) takes nothing back, and on a bare-handed station
        // nothing in hand does
        if (input || (profile.BareHanded && held != null)) return false;
        if (!stations.TryTake(cell, out var taken)) return false;
        Give(inventory, taken, 1, cell);
        return true;
    }

    /// <summary>
    /// Right-click on a tanning vat (<see cref="TanningVatManager.TryUse"/>): water, tannin or an input in hand goes in
    /// (a water bucket hands back its emptied bucket), anything else collects the tanned result or takes back a batch
    /// that has not started. On a click the vat refuses the click falls through unclaimed (a held block is spent there by
    /// the chain, never placed against the vat).
    /// Returns whether the click belonged to the vat.
    /// </summary>
    internal bool TryVatInteract(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        if (!_chunkManager.TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out _)
            || BlockType.ById[id]?.Tanning == null)
            return false;
        var vats = _world.Smithing.Vats;
        vats.Ensure(cell, id);

        var inventory = player.Inventory;
        var held = inventory.HeldItem;
        if (!vats.TryUse(cell, held?.Id ?? 0, held?.UseResultId ?? 0, out var use)) return false;
        if (use.Consume) SoundInsert(held, cell, player);
        // A held tool (the water bucket) turns into what it hands back, as pouring it out anywhere does
        var tool = inventory.SelectedToolInstance;
        if (use.Consume && tool > 0 && use.GiveId != 0)
        {
            if (!player.IsCreative)
                inventory.MorphTool(tool, use.GiveId);
            return true;
        }
        if (use.Consume && !player.IsCreative)
            inventory.ConsumeSelected();
        Give(inventory, use.GiveId, use.GiveCount, cell);
        return true;
    }

    /// <summary>
    /// Right-click on a drying rack (<see cref="Simulation.Drying.DryingRackManager.TryUse"/>): a thing it dries is hung up, its
    /// salt is rubbed in, the dry ones come off into the inventory. On a click the rack refuses the click falls through unclaimed. Returns whether
    /// the click belonged to the rack.
    /// </summary>
    internal bool TryRackInteract(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        var cell = new Vector3(x, y, z);
        var racks = _world.Smithing.Racks;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out _) || !racks.Ensure(cell, id)) return false;

        var inventory = player.Inventory;
        var held = inventory.HeldItem;
        if (!racks.TryUse(cell, held?.Id ?? 0, out var use)) return false;
        if (use.Consume) SoundInsert(held, cell, player);
        if (use.Consume && !player.IsCreative) inventory.ConsumeSelected();
        foreach (var (item, count) in DropManager.Piles(use.Gives)) Give(inventory, item, count, cell);
        return true;
    }

    // What went into the station at the cell sounds by what it is (Item.InsertSfx: fuel knocks, ore clatters, a hide
    // flops), for everyone near but the player whose own client already played it (null: nobody predicted it)
    private void SoundInsert(Item? item, Vector3 cell, PlayerContext? player)
    {
        if (item != null) _world.Sounds.PlayAt(item.InsertSfx, cell + new Vector3(0.5f), player?.PlayerId ?? 0);
    }

    // Puts count of an item into the inventory, dropping what does not fit at the cell (an authoritative world only)
    private void Give(Inventory inventory, ushort item, int count, Vector3 cell)
    {
        var left = count - inventory.AddUpTo(item, count);
        if (!_world.IsClientMode) _dropManager.Spawn(item, cell, left);
    }

    // Puts every id of a station's output into the inventory, dropping what does not fit at the cell as one pile per kind.
    // Whoever takes a finished cast or bloom out made it; a piece that was only heated keeps its hot id, which has no age
    private void GiveAll(Inventory inventory, IReadOnlyList<ushort> ids, Vector3 cell)
    {
        foreach (var (id, count) in DropManager.Piles(ids))
        {
            if (!_world.IsClientMode) inventory.NoteMade(id);
            _dropManager.Spawn(id, cell, count - inventory.AddUpTo(id, count));
        }
    }

    /// <summary>
    /// A right-click with a work station's tool on the station holding a stack it can work more than one way: claims
    /// the click (it changes nothing) and names the station in <paramref name="cell"/>, so the local player opens its
    /// recipe list on it to pick what to work. A bare station, and a stack with only one recipe offered (every input of
    /// a fleshing beam: <see cref="WorkStationManager.State.Working"/> works it with no pick), is not claimed; a pool
    /// station (a potter's table) offers every recipe of its folder, so its list opens on it bare too. A crouched empty
    /// hand on a bare-handed station takes its stack back instead (<see cref="StationTakeOut"/>).
    /// </summary>
    internal bool TryOpenWorkList(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        if (!TryAimedWorkStation(maxDistance, player, out cell, out var profile)
            || !Mining.IsStationTool(player.Inventory.HeldItem, profile) || (profile.BareHanded && player.IsSneaking))
            return false;
        return _world.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)?.OfferedHere.Count > 1;
    }

    // The work station under this player's crosshair, tracked; false when the ray lands on anything else
    private bool TryAimedWorkStation(float maxDistance, PlayerContext player, out Vector3 cell,
        out WorkStationProfile profile)
    {
        cell = default;
        profile = null!;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        return TryTrackWorkStationAt(cell, out profile);
    }

    /// <summary>Makes sure the station the cell belongs to is tracked (a kiln, a bloomery, a coke oven, a tanning vat, a quern, a spinning wheel, a loom or a work station,
    /// each tracked on its first use otherwise), so a pipe can work its ports before anyone touched it.</summary>
    internal void TrackStationAt((int X, int Y, int Z) cell)
    {
        if (TryTrackKilnAt(cell.X, cell.Y, cell.Z, out _) || TryTrackBloomeryAt(cell.X, cell.Y, cell.Z, out _)
            || CokeOvens.TryTrackAt(cell.X, cell.Y, cell.Z, out _)) return;
        var at = new Vector3(cell.X, cell.Y, cell.Z);
        if (TryTrackWorkStationAt(at, out _)) return;
        if (!_chunkManager.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) return;
        if (BlockType.ById[id]?.Tanning != null)
            _world.Smithing.Vats.Ensure(at, id);
        else if (BlockType.ById[id]?.HandStation is { } hand)
            _querns.Ensure(cell.X, cell.Y, cell.Z, hand);
        else if (BlockType.ById[id]?.ArcanaWork is { } work)
        {
            if (work.Kind == ArcanaWorkKind.Alembic) _world.Works.Alembics.Ensure(cell, id);
            else _world.Works.OrbTables.Ensure(cell, id);
        }
    }

    /// <summary>Makes sure the work station block at <paramref name="cell"/> is tracked and gives its profile. False
    /// when the cell is no work station.</summary>
    internal bool TryTrackWorkStationAt(Vector3 cell, out WorkStationProfile profile)
    {
        profile = null!;
        if (!_chunkManager.TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out _)
            || BlockType.ById[id]?.WorkStation is not { } station)
            return false;
        profile = station;
        _world.Smithing.WorkStations.Ensure(cell, id);
        return true;
    }

    /// <summary>
    /// One tool hit on the work station at <paramref name="cell"/>, if it has a recipe to work and the gap since the
    /// last hit has run down (<paramref name="slackSeconds"/> of jitter allowed). The last hit throws the recipe's result
    /// and byproduct out: into the item pipes against the station
    /// first (<see cref="World.StationOutput"/>), what they leave dropped on top of it. It also counts the result
    /// as a craft for the striker's <paramref name="quests"/> (a forged head, a scraped hide, a cut leather piece).
    /// Returns what the hit did; the caller supplies the tool's own pace. A <paramref name="machine"/>'s hit (a trip
    /// hammer's) picks the station's last result again when nothing is picked (<see cref="WorkStationManager.TryHit"/>).
    /// </summary>
    internal WorkHit WorkStationHit(Vector3 cell, float gapSeconds, float slackSeconds, QuestLog? quests,
        bool machine = false)
    {
        if (!TryTrackWorkStationAt(cell, out var profile)) return default;
        var hit = _world.Smithing.WorkStations.TryHit(cell, gapSeconds, slackSeconds, machine);
        if (hit.Kind != WorkHitKind.Finished || _world.IsClientMode) return hit;

        quests?.OnCrafted(hit.ResultId, hit.ResultCount);

        var top = cell + new Vector3(0f, 1f, 0f);
        // The finishing blow sounds for everyone near, the striker included: only this side knows it finished
        _world.Sounds.PlayAt(profile.DoneSfx, top + new Vector3(0.5f, 0f, 0.5f));
        var at = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        _world.StationOutput.ThrowOut(at, hit.ResultId, hit.ResultCount, (id, n) => _dropManager.Spawn(id, top, n));
        _world.StationOutput.ThrowOut(at, hit.ByproductId, hit.ByproductCount, (id, n) => _dropManager.Spawn(id, top, n));
        return hit;
    }

    /// <summary>
    /// Right-click on a cast mold: a cooled cast is collected into the inventory (or thrown out
    /// when there is no room), otherwise a crucible in hand starts or resumes pouring its molten
    /// metal into the pocket. A crucible click is spent either way, so a refused pour never falls
    /// through to placing anything; a block in hand falls through unclaimed and the chain spends it, so molds stack
    /// against each other only from a crouched click. A pour it binds records the mold in <see cref="LastPourCell"/>. Returns whether
    /// the click belonged to the mold.
    /// </summary>
    internal bool TryCastInteract(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var hx = (int)hit.X;
        var hy = (int)hit.Y;
        var hz = (int)hit.Z;
        if (!_chunkManager.TryGetCell(hx, hy, hz, out var hitId, out _)) return false;
        if (!ContentRegistry.IsCastMold(hitId)) return false;

        var cell = new Vector3(hx, hy, hz);
        var finished = _casting.Collect(cell);
        if (finished.Count > 0)
        {
            GiveAll(inventory, finished, cell);
            return true;
        }

        // Any vessel pours; which metal of it the mold takes is read from its contents
        if (!LiquidVessels.HoldsByMl(inventory.HeldItem)) return false;
        var instance = inventory.SelectedToolInstance;
        var stack = instance > 0 ? inventory.GetToolStack(instance) : null;
        // A connected player's pour drains that player's crucible and follows its eye
        if (stack != null && _casting.TryStartPour(cell, hitId, stack, player.Camera == null ? player : null))
        {
            LastPourCell = cell;
            _world.Sounds.PlayAt(SfxLibrary.PourGroup, cell + new Vector3(0.5f), player.PlayerId);
        }

        return true;
    }

    /// <summary>The mold cell the newest right-click chain bound a crucible's pour to, or null when it bound none
    /// (<see cref="RightClickAction"/> clears it before each chain).</summary>
    internal Vector3? LastPourCell { get; set; }

    /// <summary>
    /// Right-click on an openable block (a trapdoor, either half of a door;
    /// <see cref="BlockType.Openable"/>): flips its open bit (<see cref="DoorState"/>), and a
    /// door's other half and the other door of a double door (<see cref="DoubleDoor"/>) with it, whatever is in hand, so a held block never places against it. The flip is a state write through <see cref="Chunk.SetStateAt"/> (saved,
    /// journaled to clients and remeshed at once) with the edit-path hooks, and a client reports
    /// it as part of its prediction. Returns whether the click belonged to an openable block.
    /// </summary>
    internal bool TryToggleOpenable(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        if (!_chunkManager.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out var state)) return false;
        if (BlockType.ById[id] is not { Openable: true }) return false;
        var open = !DoorState.IsOpen(state);
        SetOpenWithOtherHalf(hit, id, state, open);
        // The other door of a double door swings with the clicked one
        if (DoubleDoor.TryGetPartner(_chunkManager, hit, id, state, out var other)
            && _chunkManager.TryGetCell((int)other.X, (int)other.Y, (int)other.Z, out var otherId, out var otherState))
            SetOpenWithOtherHalf(other, otherId, otherState, open);
        return true;
    }

    /// <summary>Opens or shuts the openable cell <paramref name="cell"/> and, both halves of a door sharing one
    /// state, its other half with it.</summary>
    private void SetOpenWithOtherHalf(Vector3 cell, ushort id, byte state, bool open)
    {
        var target = DoorState.WithOpen(state, open);
        // Before the write, so the remesh it triggers already leaves a swinging door to the door pass
        _world.DoorSwings.Start((int)cell.X, (int)cell.Y, (int)cell.Z, id, target);
        WriteCellState(cell, target);
        if (TallBlock.TryGetPartner(id, state, cell, out var partner, out var partnerId)
            && _chunkManager.TryGetCell((int)partner.X, (int)partner.Y, (int)partner.Z, out var held, out _)
            && held == partnerId)
            WriteCellState(partner, target);
    }

    /// <summary>
    /// A right-click on a chest: claims the click (no side effect, no swing) unless the player is sneaking, which
    /// leaves the click to the held item (a crouched click with a block in hand places it before this is asked). The local player opens the chest panel from the
    /// <see cref="RightClickOutcome.Container"/> outcome and asks the server (or the chest manager) for the contents; a
    /// server replaying the click claims it and does nothing. <paramref name="cell"/> is the chest's cell.
    /// </summary>
    internal bool TryOpenChest(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        cell = default;
        if (player.IsSneaking) return false;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        if (!_chunkManager.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out _)) return false;
        if (BlockType.ById[id]?.Chest == null) return false;
        cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        return true;
    }

    /// <summary>
    /// Right-click on either half of a crafting station (a block recipes name as their station, a workbench): claims the
    /// click whatever is in hand, once an upgrade in hand has had its turn, unless the player is sneaking. No side
    /// effect: a local player opens the crafting page from the <see cref="RightClickOutcome.Workbench"/> outcome, while a
    /// server replaying the click claims it and does nothing.
    /// </summary>
    internal bool TryOpenWorkbench(float maxDistance, PlayerContext player)
    {
        if (player.IsSneaking) return false;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        return _chunkManager.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out _)
               && ContentRegistry.IsCraftingStation(id);
    }

    /// <summary>
    /// Right-click on a spell table (a block with <see cref="BlockType.SpellBuilder"/>): claims the
    /// click whatever is in hand (a crouched click with a block in hand places it before this is asked).
    /// No side effect and no block entity: the caller decides what to open, so a local player opens
    /// the spell builder client-side from the <see cref="RightClickOutcome.SpellTable"/> outcome,
    /// while a server replaying the click claims it and does nothing.
    /// </summary>
    internal bool TryOpenSpellTable(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        if (!_chunkManager.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out _)) return false;
        return BlockType.ById[id] is { SpellBuilder: true };
    }

    /// <summary>
    /// A right-click on a waystone (a block with <see cref="BlockType.Waystone"/>): claims the click (no side effect, no
    /// swing) whatever is in hand, unless the player is sneaking, which leaves the click to the held item (a crouched
    /// click with a block in hand places it before this is asked). The local player discovers it and opens the waystone screen from the <see cref="RightClickOutcome.Waystone"/> outcome; a server
    /// replaying the click claims it and does nothing. A click on either half of a waystone counts, and only while the
    /// whole waystone stands (<see cref="WaystoneManager.IsWaystoneAt"/>). <paramref name="cell"/> is the waystone's
    /// cell, its lower half's, which the registry keys it by.
    /// </summary>
    internal bool TryOpenWaystone(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        cell = default;
        if (player.IsSneaking) return false;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        if (!_chunkManager.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out _)) return false;
        if (!WaystoneManager.TryGetWaystoneCell(id, (int)hit.X, (int)hit.Y, (int)hit.Z, out var waystone)
            || !WaystoneManager.IsWaystoneAt(_chunkManager, waystone.X, waystone.Y, waystone.Z)) return false;
        cell = new Vector3(waystone.X, waystone.Y, waystone.Z);
        return true;
    }

    /// <summary>
    /// A right-click on a battle tower's roof altar (the <see cref="TowerPalette.AltarBlock"/> palette block, recognized
    /// by id like the tower's piles and doors): claims the click (no side effect, no swing) unless the player is
    /// sneaking, which leaves the click to the held item (a crouched click with a block in hand places it before this
    /// is asked). The caller judges the altar or begins its ritual
    /// from the <see cref="RightClickOutcome.Altar"/> outcome. <paramref name="cell"/> is the altar's cell.
    /// </summary>
    internal bool TryUseAltar(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        cell = default;
        if (player.IsSneaking) return false;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        if (!_chunkManager.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out _)) return false;
        if (id != TowerPalette.AltarBlock) return false;
        cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        return true;
    }

    /// <summary>
    /// A right-click on a cell of a Lost Garden's gate (a block that <see cref="BlockType.Withers"/>), claimed whatever is
    /// in hand unless the player is sneaking: <paramref name="answer"/> is what the gate says to it
    /// (<see cref="Simulation.Garden.GardenManager.UseGate"/>, which opens it on the authoritative side).
    /// </summary>
    internal bool TryUseGardenGate(float maxDistance, PlayerContext player, out Simulation.Garden.GardenGateAnswer answer)
    {
        answer = default;
        if (player.IsSneaking || !_world.IsPlaying) return false;
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        int x = (int)hit.X, y = (int)hit.Y, z = (int)hit.Z;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id] is not { Withers: true }) return false;
        if (_world.Gardens.UseGate(x, y, z) is not { } found) return false;
        answer = found;
        return true;
    }

    /// <summary>
    /// Whether <paramref name="player"/> aims at a block with a right-click activation
    /// (<see cref="BlockActivation.HasRightClickActivation"/>) or at a lit campfire, which collects its cooking: the
    /// right-click chain spends a held block's click there instead of placing it against that block.
    /// </summary>
    internal bool AimsAtActivatable(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, _chunkManager, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out _)) return false;
        return BlockActivation.HasRightClickActivation(id)
               || (BlockType.ById[id]?.Renderer == BlockRenderer.BranchPile && _campfires.IsLit(x, y, z));
    }

    /// <summary>Takes the one held input a station accepted out of the hand: the held instance itself, or one of the held
    /// stack (stack-only consumption cannot remove an instance).</summary>
    internal static void SpendStationInput(Inventory inventory)
    {
        var instance = inventory.SelectedToolInstance;
        if (instance > 0)
        {
            // A bucket of liquid is only emptied
            if (inventory.GetToolStack(instance) is { Item.LiquidEmptiedId: not 0 and var emptied }) inventory.MorphTool(instance, emptied);
            else inventory.RemoveTool(instance);
            return;
        }

        inventory.ConsumeSelected();
    }

    /// <summary>Turns the block in <paramref name="cell"/> into another where it stands, through the edit hooks of
    /// <see cref="WriteCellState"/>; whatever a block entity holds there stays. False for an unloaded cell.</summary>
    internal bool ReplaceCell(Vector3 cell, ushort id, byte state)
    {
        var (x, y, z) = cell.BlockCell();
        if (_chunkManager.ChunkAt(x, y, z) is not { } chunk) return false;
        var local = cell - chunk.Position * Chunk.Size;
        var previous = chunk.SetBlockRaw((int)local.X, (int)local.Y, (int)local.Z, id, state);
        _chunkManager.MarkPlayerPlaced(x, y, z);
        _chunkManager.ImmediateRemeshWithBorders(chunk.Position, cell);
        _chunkManager.MarkEditDirty(cell, previous, id, chunk.Position);
        _fluidManager.ScheduleAround(cell);
        _leafDecay.ScheduleAround(cell);
        Edits.RaiseBlockEdited(cell);
        return true;
    }

    /// <summary>Writes a state-only change to <paramref name="cell"/> through the edit hooks (fluid, leaf decay, the
    /// edit event that saves and sends it); nothing for an unloaded cell.</summary>
    internal void WriteCellState(Vector3 cell, byte state)
    {
        var chunk = _chunkManager.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z);
        if (chunk == null || !chunk.SetStateAt(cell, state, _chunkManager)) return;
        _fluidManager.ScheduleAround(cell);
        _leafDecay.ScheduleAround(cell);
        Edits.RaiseBlockEdited(cell);
    }
}
