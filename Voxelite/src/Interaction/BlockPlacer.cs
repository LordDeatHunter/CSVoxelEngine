using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction.Planning;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// Block placement: the edit path that puts a block down against a face (the placement rules, a
/// door's upper half and the hooks every placement runs; <see cref="PlacementPlanner"/> says what goes where), the local and the server placement of a
/// player's selected block with its cost, the pick block, the last raycast placement a client's
/// intent names, and the pop a just-placed block draws with. Owned by <see cref="World"/>; main
/// thread only.
/// </summary>
internal sealed class BlockPlacer
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly FallingBlockManager _falling;
    private readonly QuernManager _querns;
    private readonly FluidManager _fluidManager;
    private readonly LeafDecayManager _leafDecay;
    private readonly BlockDebrisSystem _debris;
    private readonly bool _clientMode;
    private readonly bool _serverMode;

    private bool IsPlaying => _world.IsPlaying;
    private Camera Camera => _world.Camera;
    private IReadOnlyList<ServerPlayer> ServerPlayers => _world.ServerPlayers;
    private Action<int, int, int, ushort, byte>? BlockEdited => _world.Intents.BlockEdited;
    private BlockEditor Edits => _world.Edits;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;
    private LeftClickAction LeftClick => _world.LeftClick;

    internal BlockPlacer(World world, ChunkManager chunkManager, FallingBlockManager falling,
        QuernManager querns, FluidManager fluidManager, LeafDecayManager leafDecay, BlockDebrisSystem debris,
        bool clientMode, bool serverMode)
    {
        _debris = debris;
        _world = world;
        _chunkManager = chunkManager;
        _falling = falling;
        _querns = querns;
        _fluidManager = fluidManager;
        _leafDecay = leafDecay;
        _clientMode = clientMode;
        _serverMode = serverMode;
        Planner = new PlacementPlanner(world, chunkManager, falling);
    }

    /// <summary>What a placement would write and whether it may: the placement below and its preview both go by it.</summary>
    internal PlacementPlanner Planner { get; }

    /// <summary>The cell the last placement went into, where its pop draws.</summary>
    internal Vector3 PlacePopPosition => _placePopPosition;

    /// <summary>The block the last placement put down, which its pop draws.</summary>
    internal ushort PlacePopId => _placePopId;

    /// <summary>The hit cell the last raycast placement went against.</summary>
    internal Vector3 LastPlaceHit => _lastPlaceHit;

    /// <summary>The outward normal of the face the last raycast placement went against.</summary>
    internal Vector3 LastPlaceNormal => _lastPlaceNormal;

    // A placement pops the block in: it appears a little too big and settles into its cell
    // with one small overshoot (PlacePop), so a placement reads differently from a mining hit
    private const float PlacePopSeconds = 0.22f;
    private const float PlacePopGrow = 0.1f;

    private float _placePopElapsed = PlacePopSeconds;
    private Vector3 _placePopPosition;
    private ushort _placePopId;

    // The hit cell and face the last raycast placement went against, which a client's placement
    // intent names so the server places against the same face
    private Vector3 _lastPlaceHit;
    private Vector3 _lastPlaceNormal;

    // Growth of a just-placed block's pop: it starts a little too big and settles with one small
    // overshoot (PlacePop), rendered only while grown (the chunk mesh holds the rest-size block)
    internal float PlacePopGrowNow =>
        PlacePop.Grow(_placePopElapsed, PlacePopSeconds, PlacePopGrow);

    /// <summary>
    /// Places <paramref name="player"/>'s selected block against the face of
    /// <paramref name="hitCell"/> with outward normal <paramref name="hitNormal"/> (a target a
    /// server has already checked the player can see), spending one unless the player is creative.
    /// The block comes from the player's own selected slot and must be owned and placeable; the
    /// cell follows the placement rules (<see cref="Placement"/>, no player body or live falling
    /// cube in the way, fragile blocks on solid ground) and the state byte is the world's own
    /// (a placed log is detached, a placed leaf persistent). Returns whether one was placed.
    /// </summary>
    internal bool TryPlaceSelectedBlockAt(PlayerContext player, Vector3 hitCell, Vector3 hitNormal)
    {
        if (!IsPlaying) return false;
        var inventory = player.Inventory;
        if (!inventory.CanPlaceSelected) return false;
        if (!PlaceAgainstFace(hitCell, hitNormal, inventory.SelectedBlockId, player)) return false;
        TransferPlaced(player);
        return true;
    }

    private void TransferPlaced(PlayerContext player)
    {
        var inventory = player.Inventory;
        if (Simulation.Lanterns.LanternState.IsLantern(inventory.SelectedBlockId))
        {
            if (!_clientMode) _world.Stations.Lanterns.Place(inventory, _placePopPosition);
            return;
        }
        if (Electricity.BatteryCharges.ProfileOf(inventory.SelectedBlockId) != null)
        {
            var battery = inventory.GetToolStack(inventory.SelectedToolInstance);
            if (!_clientMode) _world.Electricity.Batteries.Place(_placePopPosition.BlockCell(), battery);
            if (!player.IsCreative && battery != null) inventory.RemoveTool(battery.InstanceId);
            return;
        }
        if (BlockType.ById[inventory.SelectedBlockId] is { FilledFormOf: not 0 and var barrel })
        {
            var carried = inventory.GetToolStack(inventory.SelectedToolInstance);
            _world.Stations.Smithing.Barrels.Place(_placePopPosition, barrel, carried);
            if (!player.IsCreative && carried != null) inventory.RemoveTool(carried.InstanceId);
            return;
        }
        if (!player.IsCreative) inventory.ConsumeSelected();
    }

    internal void AdvancePlacePop(double deltaTime)
    {
        // The placement pop's clock runs every frame on every path (a client predicts its own
        // placements), independent of the mining pop's hit-timed one
        _placePopElapsed += (float)deltaTime;
    }

    /// <summary>Places <paramref name="player"/>'s selected block where its raycast aims, spending
    /// one out of its inventory unless it is creative.</summary>
    internal bool TryPlaceSelectedBlock(float maxDistance, PlayerContext player)
    {
        if (!IsPlaying) return false;
        var inventory = player.Inventory;
        if (!inventory.CanPlaceSelected) return false;

        // Only spend a block if one actually went down (and never in creative)
        if (!TryPlaceBlockFromRaycast(maxDistance, inventory.SelectedBlockId, player)) return false;
        TransferPlaced(player);
        return true;
    }

    /// <summary>
    /// Picks the block under the crosshair into <paramref name="inventory"/>, reporting the picked
    /// block's id (0 when nothing is targeted), which a multiplayer client forwards as its
    /// <see cref="NetInventoryAction.PickBlock"/> intent.
    /// </summary>
    internal bool TryPickTargetedBlock(Inventory inventory, out ushort pickedId)
    {
        pickedId = 0;
        if (!IsPlaying) return false;
        if (!LeftClick.HasSelectedBlock) return false;
        // A wall torch is picked as the torch it was placed from (BlockType.PickId)
        var id = BlockType.PickId(Edits.BlockIdAt(LeftClick.SelectedBlockPosition));
        if (id == 0) return false;
        pickedId = id;
        return inventory.PickBlock(id, Camera.IsCreative);
    }

    /// <summary>Places a block against the face <paramref name="player"/> targets, recording the
    /// hit (the face a client's placement intent names).</summary>
    private bool TryPlaceBlockFromRaycast(float maxDistance, ushort blockId, PlayerContext player)
    {
        if (!IsPlaying) return false;
        if (blockId == 0) return false;

        var aimed = player.Raycast(maxDistance, _chunkManager, out var hitPos, out var hitNormal);
        // A crouched aim at the edge of the block underfoot bridges: the block goes beyond that edge, against the
        // support's outward face, even when the ray looks past the support down through that empty cell
        if (player.IsSneaking && TryBridgeTarget(player, maxDistance, _chunkManager, out var support, out var edgeFace))
            (aimed, hitPos, hitNormal) = (true, support, edgeFace);
        if (!aimed) return false;

        _lastPlaceHit = hitPos;
        _lastPlaceNormal = hitNormal;
        return PlaceAgainstFace(hitPos, hitNormal, blockId, player);
    }

    /// <summary>
    /// <see cref="CrouchBridge.TryTarget"/> along <paramref name="player"/>'s head ray (the camera's aim eye and
    /// direction for the local player, the context's eye and forward otherwise, which is the ray the server replays
    /// the placement with). The outline (<see cref="LeftClickAction.BridgeCell"/>) reads the same rule, so it shows
    /// where the block will go.
    /// </summary>
    private static bool TryBridgeTarget(PlayerContext player, float maxDistance, ChunkManager chunkManager,
        out Vector3 support, out Vector3 edgeFace)
    {
        var camera = player.Camera;
        return CrouchBridge.TryTarget(camera?.AimEye ?? player.Eye, camera?.LastAimDirection ?? player.Forward,
            maxDistance, chunkManager, out support, out edgeFace);
    }

    /// <summary>
    /// Places <paramref name="blockId"/> against the face of <paramref name="hitPos"/> with outward
    /// normal <paramref name="hitNormal"/> (see <see cref="PlaceBlockAtFace"/> for the rules), then
    /// lets sand placed into thin air fall. Spends nothing.
    /// </summary>
    private bool PlaceAgainstFace(Vector3 hitPos, Vector3 hitNormal, ushort blockId, PlayerContext player)
    {
        // A lantern with fuel in it goes up already burning
        var placedId = Simulation.Lanterns.LanternState.Held(player.Inventory) is { HasFuel: true } ? BlockType.LitId(blockId) : blockId;
        // A filled barrel is set down as the barrel it is, and its contents follow (TransferPlaced)
        if (BlockType.ById[blockId] is { FilledFormOf: not 0 and var barrel }) placedId = barrel;
        if (!PlaceBlockAtFace(hitPos, hitNormal, placedId, state: 0, player.ViewDirection, out var placePos)) return false;

        // The selected block counts, before any wall mount renamed it (a torch, not a wall torch)
        player.Quests?.OnPlaced(blockId);
        LocalPlayer.PunchSwing();
        PuffPlaced(placePos, hitNormal, blockId);
        // Heard by everyone near; the placing player's own client already played its prediction
        if (BlockType.PlaceSfxOf(blockId) is { } placeSfx)
            _world.Sounds.PlayAt(placeSfx, placePos + new Vector3(0.5f), player.PlayerId);
        // Sand placed into thin air falls at once instead of hovering (stackable piles never
        // fall - the registry forbids the combination - so only the block path topples). A
        // client never ticks falling blocks, so it leaves the fall to the server, which topples
        // the placement it replays and broadcasts the cells.
        if (!_clientMode)
            _falling.Disturb(_chunkManager, _fluidManager, (int)placePos.X, (int)placePos.Y, (int)placePos.Z);
        return true;
    }

    /// <summary>
    /// A small puff of the placed block's own chips off the face it was pressed against. Cosmetic, so a
    /// headless server never raises it; only a solid block puffs (a torch or a flower sets down
    /// quietly).
    /// </summary>
    private void PuffPlaced(Vector3 placedCell, Vector3 hitNormal, ushort blockId)
    {
        if (_serverMode || !BlockType.IsSolid(blockId)) return;
        var contact = placedCell + new Vector3(0.5f) - hitNormal * 0.5f;
        _debris.Puff(contact, placedCell, blockId, JuiceConfig.PlaceDustCount, JuiceConfig.PlaceDustSpeed,
            JuiceConfig.PlaceDustSize, columns: _chunkManager.ColumnSource);
    }

    // How far a body may reach into a cell and still not be in its way: a mob standing right beside or on it. Its box
    // test has a slack of its own to take back first (Mob.OverlapsBox)
    private const float BodyTouchBlocks = 0.06f;

    /// <summary>
    /// Whether a solid block in <paramref name="cell"/> would close over a body: any living player's (a server's connected
    /// players; elsewhere the local one and, on a client, the others it is shown), any mob's but an ambient critter's, or
    /// primed blocks.
    /// </summary>
    internal bool BodyBlocksPlacement(Vector3 cell)
    {
        if (_serverMode)
        {
            foreach (var player in ServerPlayers)
                if (!player.IsDead && PlayerContext.BodyOverlapsCell(player.Position, cell))
                    return true;
        }
        else
        {
            if (Camera.OverlapsPlayer(cell)) return true;
            foreach (var player in _world.Others.Players)
                if (!player.IsDead && PlayerContext.BodyOverlapsCell(player.Eye, cell))
                    return true;
        }

        var center = cell.Floor() + new Vector3(0.5f);
        foreach (var mob in _world.Mobs)
            if (!mob.IsAmbient && !mob.IsDead && mob.OverlapsBox(center, 0.5f - BodyTouchBlocks))
                return true;
        foreach (var primed in _world.Explosions.Primed)
        {
            var apart = Vector3.Abs(primed.Position - center);
            if (MathF.Max(apart.X, MathF.Max(apart.Y, apart.Z)) < 0.5f + PrimedBlock.HalfExtent - BodyTouchBlocks)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Places one block against a raycast hit face, whole or not at all, exactly as <see cref="PlacementPlanner.Plan"/> says:
    /// every cell of it, each with the placement hooks. <paramref name="state"/> rides into the state byte (a fresh rock
    /// pile starts at 1) and <paramref name="placedCell"/> reports the cell its own (lower, main) half went into.
    /// Returns whether one was placed, without spending anything; a refusal with a reason is told to the local player.
    /// </summary>
    internal bool PlaceBlockAtFace(Vector3 hitPos, Vector3 hitNormal, ushort blockId, byte state,
        Vector3 viewDirection, out Vector3 placedCell)
    {
        placedCell = default;
        if (Planner.Plan(hitPos, hitNormal, blockId, state, viewDirection) is not { } plan) return false;
        placedCell = plan.Main.Cell;
        if (!plan.Fits)
        {
            if (plan.Refusal != null && !_serverMode) _world.Hud.Toast.Show(plan.Refusal);
            return false;
        }

        if (BlockType.ById[plan.Main.Id] is { WheelRimId: not 0 })
        {
            _world.Wheels.Place(plan);
        }
        else
        {
            foreach (var planned in plan.Cells)
                if (!Write(planned) && planned == plan.Main)
                    return false;
        }

        StartPlacePop(plan.Main.Cell, plan.Main.Id);
        return true;
    }

    /// <summary>What follows a finished block taking a cell at once, besides the hooks of the write itself: its pop, its
    /// place sound, and a block in thin air falls.</summary>
    internal void Settle(Vector3 cell, ushort blockId)
    {
        StartPlacePop(cell, blockId);
        if (BlockType.PlaceSfxOf(blockId) is { } placeSfx) _world.Sounds.PlayAt(placeSfx, cell + new Vector3(0.5f));
        _falling.Disturb(_chunkManager, _fluidManager, (int)cell.X, (int)cell.Y, (int)cell.Z);
    }

    /// <summary>Writes one planned cell and runs the placement hooks for it.</summary>
    internal bool Write(in PlannedCell planned)
    {
        var (cell, blockId, state) = planned;
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (_chunkManager.ChunkAt(x, y, z) is not { } chunk || !chunk.PlaceBlockAt(cell, blockId, _chunkManager, state))
            return false;

        // The chunk only meshes a quern's base: register the cell so its plate draws at
        // rest until it is inserted into or spun.
        if (BlockType.ById[blockId]?.HandStation is { } hand) _querns.Ensure(x, y, z, hand);

        // A block placed into water displaces it, so the neighbors recompute their levels
        _fluidManager.ScheduleAround(cell);
        _leafDecay.ScheduleAround(cell);
        BlockEdited?.Invoke(x, y, z, blockId, state);
        return true;
    }

    // The placement pop: the block appears a little too big and settles into its cell
    // (rendered in the select pass); the upper half of a door rides along with its lower
    private void StartPlacePop(Vector3 cell, ushort blockId)
    {
        _placePopElapsed = 0f;
        _placePopPosition = cell;
        _placePopId = blockId;
    }

    /// <summary>
    /// The plan of placing the block in the local player's hand where they aim, by the very target and rules a click would
    /// take, when it fills more than one cell (<see cref="PlacementPlan.FillsSeveralCells"/>); null with nothing in reach or
    /// anything else in hand.
    /// </summary>
    internal PlacementPlan? Preview()
    {
        var inventory = _world.Inventory;
        if (!IsPlaying || !inventory.CanPlaceSelected
                       || !PlacementPlan.FillsSeveralCells(BlockType.ById[inventory.SelectedBlockId]))
            return null;
        Vector3 hit, normal;
        if (LeftClick.BridgeCell is { } bridge) (hit, normal) = (bridge - LeftClick.BridgeFace, LeftClick.BridgeFace);
        else if (LeftClick.HasSelectedBlock) (hit, normal) = (LeftClick.SelectedBlockPosition, LeftClick.SelectedFaceNormal);
        else return null;
        return Planner.Plan(hit, normal, inventory.SelectedBlockId, state: 0, LocalPlayer.LocalContext().ViewDirection);
    }

    /// <summary>Whether the Lost Garden holding <paramref name="cell"/> refuses <paramref name="blockId"/> there
    /// (<see cref="GardenManager.RefusesPlacing"/>), telling the local player why unless <paramref name="quiet"/>. A client
    /// asks the same rule before its server does, so its player is told at once and a server says nothing.</summary>
    internal bool RefusedByGarden(Vector3 cell, ushort blockId, bool quiet = false)
    {
        if (!_world.Landmarks.Gardens.RefusesPlacing((int)cell.X, (int)cell.Y, (int)cell.Z, blockId)) return false;
        if (!quiet && !_serverMode) _world.Hud.Toast.Show(GardenManager.RefusalText);
        return true;
    }
}
