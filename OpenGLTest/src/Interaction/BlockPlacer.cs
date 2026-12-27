using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Interaction.Wheels;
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
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction;

/// <summary>
/// Block placement: the edit path that puts a block down against a face (the placement rules, a
/// door's upper half and the hooks every placement runs), the local and the server placement of a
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
    private Action<int, int, int, ushort, byte>? BlockEdited => _world.BlockEdited;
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
    }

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
            if (!_clientMode) _world.Lanterns.Place(inventory, _placePopPosition);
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
    /// primed TNT.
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
            foreach (var player in _world.RemotePlayers)
                if (!player.IsDead && PlayerContext.BodyOverlapsCell(player.Eye, cell))
                    return true;
        }

        var center = cell.Floor() + new Vector3(0.5f);
        foreach (var mob in _world.Mobs)
            if (!mob.IsAmbient && !mob.IsDead && mob.OverlapsBox(center, 0.5f - BodyTouchBlocks))
                return true;
        foreach (var tnt in _world.PrimedTnt)
        {
            var apart = Vector3.Abs(tnt.Position - center);
            if (MathF.Max(apart.X, MathF.Max(apart.Y, apart.Z)) < 0.5f + PrimedTnt.HalfExtent - BodyTouchBlocks)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Guards and grounds one block against a raycast hit face: live cubes and a player's
    /// body refuse solid entries, fragile blocks need solid ground, and a placement into
    /// water displaces it. The filled cell is the neighbor across the hit face, or the hit
    /// cell itself when it holds a stack a placement may take over (layered snow), which it
    /// overwrites in place. <paramref name="state"/> rides into the state byte (a fresh rock
    /// pile starts at 1) and <paramref name="placedCell"/> reports the cell that was filled.
    /// <paramref name="viewDirection"/> is the placing player's look, which faces a block that
    /// takes its facing from it (stairs, <see cref="Placement.LookFacing"/>).
    /// Returns whether one was placed, without spending anything.
    /// </summary>
    internal bool PlaceBlockAtFace(Vector3 hitPos, Vector3 hitNormal, ushort blockId, byte state,
        Vector3 viewDirection, out Vector3 placedCell)
    {
        placedCell = Placement.TargetCell(hitPos, hitNormal, Edits.BlockIdAt(hitPos),
            _chunkManager.GetStateGlobal((int)hitPos.X, (int)hitPos.Y, (int)hitPos.Z), blockId);
        // A rope held against a rope lengthens it: the new cell goes under the chain's lowest
        if (BlockSupport.TryChainEnd(blockId, hitPos, _chunkManager, out var chainEnd))
            placedCell = chainEnd;
        var placePos = placedCell;
        var chunkPos = VoxelCoords.ChunkPosOf(placePos);

        if (!_chunkManager.Chunks.TryGetValue(chunkPos, out var chunk)) return false;

        // A torch against a block's side becomes its wall torch, leaning out from that wall (the
        // facing rides in the state byte); under a ceiling it has nothing to hang from
        if (!Placement.TryMount(blockId, state, hitNormal, placePos == hitPos, viewDirection, out blockId, out state))
            return false;

        if (RefusedByGarden(placePos, blockId)) return false;

        // A big wheel fills nine cells or none (WheelEdits, which checks and hooks each of them)
        if (BlockType.ById[blockId] is { WheelRimId: not 0 })
        {
            if (!_world.Wheels.TryPlace(placePos, blockId, state)) return false;
            StartPlacePop(placePos, blockId);
            return true;
        }

        // A flame water puts out (a torch) is never set into water or any other fluid
        if (BlockType.IsDoused(blockId) && BlockType.IsFluid(Edits.BlockIdAt(placePos)))
            return false;

        // A live cube owns its cell until it lands: placing into one would cement the cube
        // inside the new block, so the placement fails and the caller keeps its item.
        if (_falling.OverlapsAny((int)placePos.X, (int)placePos.Y, (int)placePos.Z))
            return false;

        // A solid block inside a player's or a mob's body would trap them (or force the physics to
        // shove them out); non-solid blocks are fine to stand in. Flying is noclip but the
        // placement is still refused, so dropping out of flight never leaves the player buried.
        if (BlockType.IsSolid(blockId) && BodyBlocksPlacement(placePos))
            return false;
        // Track crosses cells without filling them: a solid block where its rails or a rider go is refused
        if (BlockType.IsSolid(blockId) && _world.Railway.KeepsFree((int)placePos.X, (int)placePos.Y, (int)placePos.Z))
            return false;
        // Fragile blocks need something solid holding them up (the ground, or the wall a wall
        // torch hangs on), a torch a full block face: a flower planted into mid-air would hover
        // until anything remeshed it, so the placement fails and the caller keeps its item
        if (BlockSupport.TryGetSupportCell(blockId, state, placePos, out var support)
            && !BlockSupport.CanHold(blockId, Edits.BlockIdAt(support),
                _chunkManager.GetStateGlobal((int)support.X, (int)support.Y, (int)support.Z)))
            return false;

        // A placed log is building material, not part of a tree: it is a plain full cube that
        // never connects to tree wood around it and never fells (see TreeWoodShape.Connects)
        if (BlockType.IsTreeWood(blockId) && state == 0) state = WoodState.Detached;
        // A placed leaf is decoration, not canopy: persistent, so no missing tip ever decays it
        if (TreeGenerator.IsLeaf(blockId) && state == 0) state = LeafState.Encode(0, persistent: true);

        // A door set beside a single door's free edge hangs mirrored, so the two make a double door
        if (BlockType.ById[blockId] is { SideHinged: true })
            state = DoubleDoor.PlacedState(_chunkManager, placePos, DoorState.Facing(state));

        // A door needs the cell above free for its upper half too, or nothing is placed or spent
        var upperId = BlockType.ById[blockId]?.UpperHalfId ?? 0;
        if (upperId != 0 && !CanPlacePartner(placePos + Vector3.UnitY, upperId)) return false;

        // A wide block's side half goes to the placer's right (a long block's behind it, away from the placer); with
        // only the opposite cell free the main half moves there so the side half takes the aimed cell; with neither,
        // nothing is placed or spent
        var sideId = BlockType.ById[blockId]?.SideHalfId ?? 0;
        var sideCell = Vector3.Zero;
        if (sideId != 0)
        {
            var offset = TallBlock.SideOffset(state & 3, BlockType.ById[blockId]!.SideHalfBehind);
            if (CanPlacePartner(placePos + offset, sideId))
                sideCell = placePos + offset;
            else if (CanPlacePartner(placePos - offset, blockId) && !_falling.OverlapsAny((int)(placePos.X - offset.X),
                         (int)placePos.Y, (int)(placePos.Z - offset.Z)))
            {
                sideCell = placePos;
                placePos -= offset;
                placedCell = placePos;
                chunkPos = VoxelCoords.ChunkPosOf(placePos);
                if (!_chunkManager.Chunks.TryGetValue(chunkPos, out chunk)) return false;
            }
            else
                return false;
        }

        if (!chunk.PlaceBlockAt(placePos, blockId, _chunkManager, state)) return false;

        // The chunk only meshes a quern's base: register the cell so its plate draws at
        // rest until it is inserted into or spun.
        if (BlockType.ById[blockId]?.Renderer == BlockRenderer.Quern)
            _querns.Ensure((int)placePos.X, (int)placePos.Y, (int)placePos.Z);

        // A block placed into water displaces it, so the neighbors recompute their levels
        _fluidManager.ScheduleAround(placePos);
        _leafDecay.ScheduleAround(placePos);
        BlockEdited?.Invoke((int)placePos.X, (int)placePos.Y, (int)placePos.Z, blockId, state);
        if (upperId != 0)
            PlacePartner(placePos + Vector3.UnitY, upperId, Placement.PlacedStageOf(upperId, state));
        if (sideId != 0)
            PlacePartner(sideCell, sideId, state);

        StartPlacePop(placePos, blockId);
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
    /// The cells the big wheel in the local player's hand would fill where they aim (<see cref="WheelEdits.Preview"/>), by the
    /// very target a placement would take; empty with nothing in reach or anything else in hand.
    /// </summary>
    internal IEnumerable<GhostSpot> WheelPreview()
    {
        var inventory = _world.Inventory;
        if (!IsPlaying || !inventory.CanPlaceSelected || BlockType.ById[inventory.SelectedBlockId] is not { WheelRimId: not 0 } wheel)
            return [];
        Vector3 hit, normal;
        if (LeftClick.BridgeCell is { } bridge) (hit, normal) = (bridge - LeftClick.BridgeFace, LeftClick.BridgeFace);
        else if (LeftClick.HasSelectedBlock) (hit, normal) = (LeftClick.SelectedBlockPosition, LeftClick.SelectedFaceNormal);
        else return [];

        var cell = Placement.TargetCell(hit, normal, Edits.BlockIdAt(hit),
            _chunkManager.GetStateGlobal((int)hit.X, (int)hit.Y, (int)hit.Z), wheel.Id);
        return Placement.TryMount(wheel.Id, 0, normal, cell == hit, Camera.LastAimDirection, out var id, out var state)
            ? _world.Wheels.Preview(cell, id, state)
            : [];
    }

    /// <summary>Whether the Lost Garden holding <paramref name="cell"/> refuses <paramref name="blockId"/> there
    /// (<see cref="GardenManager.RefusesPlacing"/>), telling the local player why unless <paramref name="quiet"/>. A client
    /// asks the same rule before its server does, so its player is told at once and a server says nothing.</summary>
    internal bool RefusedByGarden(Vector3 cell, ushort blockId, bool quiet = false)
    {
        if (!_world.Gardens.RefusesPlacing((int)cell.X, (int)cell.Y, (int)cell.Z, blockId)) return false;
        if (!quiet && !_serverMode) _world.Toast.Show(GardenManager.RefusalText);
        return true;
    }

    /// <summary>Whether a two-cell block's other half <paramref name="upperId"/> (a door's top, a workbench's side) may go
    /// into <paramref name="cell"/>: loaded, holding nothing a placement may not take over, no live falling cube in it and
    /// no player's body in the way.</summary>
    private bool CanPlacePartner(Vector3 cell, ushort upperId)
    {
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out var state) || !Placement.CanOccupy(id, state, upperId))
            return false;
        if (_falling.OverlapsAny(x, y, z) || RefusedByGarden(cell, upperId, quiet: true)) return false;
        return !(BlockType.IsSolid(upperId) && BodyBlocksPlacement(cell));
    }

    /// <summary>Writes a two-cell block's other half (a door's top, a workbench's side) beside its just-placed half, with
    /// the state byte the two share (or the stage a staged half is planted in), and runs the placement hooks for it.</summary>
    private void PlacePartner(Vector3 cell, ushort upperId, byte state)
    {
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (_chunkManager.ChunkAt(x, y, z) is not { } chunk || !chunk.PlaceBlockAt(cell, upperId, _chunkManager, state))
            return;
        _fluidManager.ScheduleAround(cell);
        _leafDecay.ScheduleAround(cell);
        BlockEdited?.Invoke(x, y, z, upperId, state);
    }
}
