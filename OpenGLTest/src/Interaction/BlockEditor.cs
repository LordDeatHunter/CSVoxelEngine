using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Juice;
using VoxelEngine.Lod;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction;

/// <summary>
/// The block edit paths that take blocks away or rewrite them in place: a break with everything it
/// sets off (felling, a multiblock revert, a tall block's partner, loot, station hand-backs, the
/// support pops and topples), a multiblock conversion, the toppling trees a fell launches, and the
/// edit hooks the other paths share (the far-LOD notify and a client's prediction report), each
/// keeping the fluid, leaf-decay, gravity, LOD and canopy hooks in their order. Owned by
/// <see cref="World"/>, which keeps the toppling-tree list it fills; main thread only.
/// </summary>
internal sealed class BlockEditor
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly BlockDebrisSystem _debris;
    private readonly DropManager _dropManager;
    private readonly CampfireManager _campfires;
    private readonly QuernManager _querns;
    private readonly KilnManager _kilns;
    private readonly CastingManager _casting;
    private readonly FluidManager _fluidManager;
    private readonly LeafDecayManager _leafDecay;
    private readonly LodManager _lodManager;
    private readonly LeafParticleSystem _leaves;
    private readonly FallingBlockManager _falling;
    private readonly List<TopplingTree> _toppling;
    private readonly bool _clientMode;
    private readonly bool _serverMode;

    /// <summary>The trees this server felled since the last pump, which <see cref="Networking.ServerSide.ServerBroadcasts"/>
    /// sends to every client and clears; always empty off a server.</summary>
    internal List<TreeFell> PendingFells { get; } = [];

    private bool IsPlaying => _world.IsPlaying;
    private Camera Camera => _world.Camera;
    private Action<int, int, int, ushort, byte>? BlockEdited => _world.BlockEdited;

    internal BlockEditor(World world, ChunkManager chunkManager, BlockDebrisSystem debris, DropManager dropManager,
        CampfireManager campfires, QuernManager querns, KilnManager kilns, CastingManager casting,
        FluidManager fluidManager, LeafDecayManager leafDecay, LodManager lodManager, LeafParticleSystem leaves,
        FallingBlockManager falling, List<TopplingTree> toppling, bool clientMode, bool serverMode)
    {
        _world = world;
        _chunkManager = chunkManager;
        _debris = debris;
        _dropManager = dropManager;
        _campfires = campfires;
        _querns = querns;
        _kilns = kilns;
        _casting = casting;
        _fluidManager = fluidManager;
        _leafDecay = leafDecay;
        _lodManager = lodManager;
        _leaves = leaves;
        _falling = falling;
        _toppling = toppling;
        _clientMode = clientMode;
        _serverMode = serverMode;
    }

    /// <summary>
    /// Breaks the block in <paramref name="cell"/> for <paramref name="player"/> with every
    /// consequence a local break has (<see cref="RemoveBlock"/>): wood fells what it held up, any
    /// cell of a multiblock reverts the structure, loot drops unless the player is creative, a
    /// station hands back what it held, fragile blocks above pop and sand above topples, and the
    /// fluid, leaf-decay, far-LOD and canopy hooks all run. A server calls it once a player's mining
    /// was judged complete. Returns whether the cell was cleared; false for an unloaded chunk, air,
    /// a fluid or an unbreakable block (never mined), or while the world is not playing.
    /// </summary>
    internal bool BreakBlockFor(PlayerContext player, Vector3 cell)
    {
        if (!IsPlaying) return false;
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out _) || id == 0 || BlockType.IsFluid(id)
            || BlockType.IsUnbreakable(id))
            return false;
        RemoveBlock(cell, player);
        // A broken trunk root stays behind as its stump, so the cell need not end as air, only as something else
        return _chunkManager.TryGetCell(x, y, z, out var after, out _) && after != id;
    }

    /// <summary>
    /// Block id at a world position; 0 (air) for unloaded chunks.
    /// </summary>
    internal ushort BlockIdAt(Vector3 blockPos)
    {
        // blockPos components are floored floats, so the int casts are exact
        return _chunkManager.GetBlockGlobal((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z);
    }

    /// <summary>
    /// Breaks the block at <paramref name="blockPos"/> for <paramref name="player"/>, with
    /// everything a break sets off. A creative player's break drops nothing (trees still fall).
    /// On a multiplayer client this is the local prediction only: no loot is rolled, no station
    /// hands anything back and nothing fells or topples, since the server runs the real break and
    /// broadcasts what it did.
    /// </summary>
    internal void RemoveBlock(Vector3 blockPos, PlayerContext player, bool pickedUp = false)
    {
        var chunkPos = VoxelCoords.ChunkPosOf(blockPos);

        if (!_chunkManager.Chunks.TryGetValue(chunkPos, out var chunk)) return;

        // Read the id and state before the block goes away, so the drop knows what it is
        // (a player-built rock pile drops its own count, not the worldgen hash)
        var brokenId = BlockIdAt(blockPos);
        var brokenState = _chunkManager.GetStateGlobal((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z);

        // Water is not mineable: only a bucket takes it out (and its hardness of 0 would
        // otherwise pop it on first contact)
        if (BlockType.IsFluid(brokenId)) return;

        // Nothing removes an unbreakable block, creative and a client's prediction included: no
        // debris, no hooks, no BlockEdited
        if (BlockType.IsUnbreakable(brokenId)) return;

        _debris.Burst(blockPos, brokenId, ParticleConfig.BlockDebrisOnBreak,
            columns: _chunkManager.ColumnSource);

        // Creative breaks drop nothing, but trees still fall. A client rolls no loot at all: what
        // a break drops is the server's, and reaches the client as drops it can pick up.
        var creative = player.IsCreative;
        var dropsLoot = !creative && !_clientMode;
        // Stations hand back what they held only where they really run
        var stationDrops = _clientMode ? null : _dropManager;

        // A mined wood block fells whatever it was holding up instead of dropping one
        // block (see FellWood): a trunk cut drops the crown, a branch cut only its children.
        // A multiplayer client fells nothing itself: it clears the cut cell like any other block
        // and forwards it, and what the server makes of the cut arrives in its broadcast.
        if (BlockType.IsTreeWood(brokenId) && !_clientMode)
            FellWood(blockPos, brokenId, brokenState, chunk, creative, player.Eye, player);
        // Mining any cell of a multiblock takes the whole structure apart instead of leaving
        // invisible part cells standing (see RevertMultiblock)
        else if (Multiblock.IsMultiblockCell(brokenId))
            RevertMultiblock(blockPos, brokenId, chunk, dropsLoot);
        // Either half of a door takes the other down with it and drops the door once (see
        // RemoveTallBlock)
        else if (TallBlock.TryGetPartner(brokenId, brokenState, blockPos, out var partnerCell, out var partnerId))
            RemoveTallBlock(blockPos, brokenId, partnerCell, partnerId, chunk, dropsLoot, player);
        // Everything else rolls its loot table, but only once a block was actually cleared
        else if (Simulation.Lanterns.LanternState.IsLantern(brokenId))
        {
            var stack = !_clientMode ? _world.Lanterns.Open(_chunkManager, blockPos.BlockCell()) : null;
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && !_clientMode)
            {
                _world.Lanterns.Take(blockPos.BlockCell());
                if (!pickedUp && stack != null)
                    _dropManager.SpawnInstance(stack, blockPos + new Vector3(.5f));
            }
        }
        // A standing crucible hands its vessel back with its metal, even in creative (the vessel is not loot)
        else if (Simulation.Crucibles.StandingCrucibleManager.IsStand(brokenId))
        {
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && !_clientMode)
            {
                var vessel = _world.StandingCrucibles.Take(blockPos.BlockCell());
                if (!pickedUp) _dropManager.SpawnInstance(vessel, blockPos + new Vector3(.5f));
            }
        }
        else if (chunk.RemoveBlockAt(blockPos, _chunkManager))
        {
            // A hammer crushes what it breaks: the block (or its drops) come out as the quern would grind them
            if (dropsLoot)
                _dropManager.SpawnLoot(brokenId, blockPos,
                    DropManager.PileCount(brokenId, brokenState),
                    DropManager.PileSecondary(brokenId, brokenState),
                    brokenState, crush: Mining.IsHammer(player.Inventory.HeldItem));
            if (BlockType.ById[brokenId]?.Renderer == BlockRenderer.BranchPile)
                _campfires.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, stationDrops);
            if (BlockType.ById[brokenId]?.Renderer == BlockRenderer.IngotPile)
                _world.IngotPiles.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, stationDrops);
            if (BlockType.ById[brokenId]?.Renderer == BlockRenderer.Quern)
                _querns.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, stationDrops);
            // A broken chest spills what it holds (a ruin chest nobody opened rolls its loot first)
            if (BlockType.ById[brokenId]?.Chest is { } chest)
                _world.Chests.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, chest, brokenState,
                    stationDrops);
            // A mined mold throws out a cast that had already set, even in creative - the mold
            // block itself is what creative withholds, not the metal someone poured into it
            if (ContentRegistry.IsCastMold(brokenId))
                _casting.NotifyBlockRemoved(blockPos, stationDrops);
        }

        // A two-cell plant's top takes the base it names down with it (BlockType.BreaksHolder): the base goes through
        // this same path, so it rolls its own loot and runs every hook
        if (BlockIdAt(blockPos) == 0 && BlockType.ById[brokenId] is { BreaksHolder: true } dependent
            && BlockIdAt(blockPos - Vector3.UnitY) == dependent.SupportBlockId)
            RemoveBlock(blockPos - Vector3.UnitY, player);

        // A mined waystone (either half: the pair came down together above) stays in its discoverers' lists, marked
        // lost once under its lower half's cell. A client keeps no registry; the server's answer to the break decides.
        if (!_clientMode && BlockIdAt(blockPos) == 0
            && WaystoneManager.TryGetWaystoneCell(brokenId, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, out var waystone))
            _world.Waystones.NotifyBlockRemoved(waystone.X, waystone.Y, waystone.Z);

        // An egg sac hatches its spiders where it stood, however it broke (a blow, a body landing on it, a passer-by
        // bursting it); a client hatches nothing, the server's spiders reach it as mobs
        if (!_clientMode && BlockIdAt(blockPos) == 0 && BlockType.ById[brokenId]?.Hatch is { } hatch)
            _world.Dens?.Hatch(blockPos, hatch);

        // Mined earth now and then turns up a worm (a block whose file says `worms`); a client turns up nothing, the
        // server's worm reaches it as a mob
        if (!_clientMode && BlockIdAt(blockPos) == 0 && BlockType.ById[brokenId] is { Worms: true })
            _world.TurnUpWorm(blockPos);

        // Water beside or above the hole pours into it on the next fluid tick
        _fluidManager.ScheduleAround(blockPos);
        // Leaves fed by a mined tip, and wood whose parent this was, re-derive on the next decay tick
        _leafDecay.ScheduleAround(blockPos);

        // Keep the far LOD on the current terrain: a mined top lowers the column's surface, a
        // dig below it keeps the buried shell under the newly exposed hole
        // (blockPos components are floored floats, so the int casts are exact)
        NotifyLodEdit((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z);

        // Wood and leaves are never surface-solid and sit above the terrain, so the surface
        // record above never fires for them - yet the far LOD draws their canopy. Disturb it
        // and rebuild regardless. A client's far LOD is the server's (streamed through
        // LodNetCodec), so it disturbs no canopy table of its own and only bursts the leaves.
        if (TreeGenerator.IsTreeBlock(brokenId))
        {
            if (!_clientMode)
            {
                TreeGenerator.PoisonCanopy((int)blockPos.X, (int)blockPos.Z, TreeGenerator.SingleEditPoisonRadius);
                _lodManager.MarkEditedColumn((int)blockPos.X, (int)blockPos.Z);
            }
            _leaves.Burst(blockPos, brokenId, ParticleConfig.LeafParticleBurstMined, columns: _chunkManager.ColumnSource);
        }

        // Pebbles, torches and their kind need the block holding them up: pop whatever the break
        // held (the block right above, a wall torch on a side). This routes through the normal
        // break path, so it rolls its loot; its own check then no-ops on air, so the recursion
        // always terminates.
        PopUnsupportedAround(blockPos, player);
        var above = blockPos + Vector3.UnitY;

        // Sand and its kind need the block under them too, but they topple into a falling
        // cube instead of popping: a no-op unless a falls block sits right above the break,
        // and its own check chains the rest of the column. A client simulates no falling
        // blocks: the server topples them and broadcasts the cells.
        if (!_clientMode)
            _falling.TryTopple(_chunkManager, _lodManager, _fluidManager,
                (int)above.X, (int)above.Y, (int)above.Z);
        // The mined cell ends as air on every path (plain break, felling, a multiblock revert);
        // a client tags it as predicted, so the server's answer to the break is told from older
        // broadcasts
        if (BlockIdAt(blockPos) == 0)
            BlockEdited?.Invoke((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, 0, 0);
    }

    /// <summary>
    /// Breaks every support-fragile block the emptied cell <paramref name="holder"/> was holding
    /// up (see <see cref="BlockSupport"/>): the pebble or floor torch right above it and a wall
    /// torch on any side, never a wall torch that merely stood over it. Each goes through
    /// <see cref="RemoveBlock"/>, so it rolls its loot and its own dependents are checked in turn.
    /// Nothing pops while the cell still holds something solid.
    /// </summary>
    private void PopUnsupportedAround(Vector3 holder, PlayerContext player)
    {
        if (BlockType.IsSolid(BlockIdAt(holder))) return;
        for (var face = 0; face < 6; face++)
        {
            var cell = holder + Chunk.CubeFaces[face].normal;
            var id = BlockIdAt(cell);
            if (id == 0) continue;
            var state = _chunkManager.GetStateGlobal((int)cell.X, (int)cell.Y, (int)cell.Z);
            if (BlockSupport.IsHeldUpBy(id, state, cell, holder))
                RemoveBlock(cell, player);
        }
    }

    /// <summary>
    /// Fells the wood a mined wood block was holding up: collects the severed part (the break
    /// plus its children - a branch cut leaves the trunk standing), clears it in one batch
    /// (same pattern as a TNT blast), and launches a toppling entity that drops its blocks
    /// once it has lain still. Player-placed (detached) logs are not trees: they pop out as a
    /// plain drop with no entity and no animation. A lone block with no children just drops
    /// as-is. A creative break (<paramref name="creative"/>) still topples, but drops nothing.
    /// The tree tips away from <paramref name="feller"/>, the eye of whoever cut it, and anything
    /// the felled cells held up (a torch on the trunk) pops for <paramref name="player"/>.
    /// </summary>
    private void FellWood(Vector3 blockPos, ushort brokenId, byte brokenState, Chunk chunk, bool creative,
        Vector3 feller, PlayerContext player)
    {
        var x = (int)blockPos.X;
        var y = (int)blockPos.Y;
        var z = (int)blockPos.Z;

        // Player-built logs never topple: no entity, no animation, just a drop.
        // RemoveBlockAt remeshes, so unlike the batch paths below nothing lingers.
        if (WoodState.IsDetached(brokenState) || _chunkManager.IsPlayerPlaced(x, y, z))
        {
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && !creative)
                _dropManager.SpawnLoot(brokenId, blockPos, state: brokenState);
            _fluidManager.ScheduleAround(blockPos);
            _leafDecay.ScheduleAround(blockPos);
            return;
        }

        var collected = TopplingTree.Collect(_chunkManager, blockPos, brokenId, brokenState);
        var leavesStump = TreeStump.TryFind(brokenId, brokenState, out var stumpId);
        if (collected.Count < 2 && leavesStump)
        {
            // A trunk with nothing above its root: the root itself becomes the stump
            var lone = new HashSet<Vector3>();
            var loneLowest = new Dictionary<(int X, int Z), int>();
            var loneMin = blockPos;
            var loneMax = blockPos;
            LeaveStump(blockPos, stumpId, lone, loneLowest, ref loneMin, ref loneMax);
            foreach (var chunkPos in lone)
            {
                if (!_chunkManager.Chunks.TryGetValue(chunkPos, out var touched)) continue;
                touched.RemeshAfterBatchEdit(_chunkManager);
                _chunkManager.ImmediateRemesh(chunkPos);
            }
            _fluidManager.ScheduleAround(blockPos);
            _leafDecay.ScheduleAround(blockPos);
            return;
        }
        if (collected.Count < 2)
        {
            // Nothing was held up by this block: drop it as-is through the normal
            // single-block path, which remeshes synchronously.
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && !creative)
                _dropManager.SpawnLoot(brokenId, blockPos, state: brokenState);
            _fluidManager.ScheduleAround(blockPos);
            _leafDecay.ScheduleAround(blockPos);
            return;
        }

        // The root stays behind as the stump, so it does not fall with the tree
        if (leavesStump) collected.RemoveAll(block => block.Cell == blockPos);

        var touchedChunks = new HashSet<Vector3>();
        var lowestY = new Dictionary<(int X, int Z), int>();
        var min = blockPos;
        var max = blockPos;
        foreach (var block in collected)
        {
            var chunkPos = VoxelCoords.ChunkPosOf(block.Cell);
            if (!_chunkManager.Chunks.TryGetValue(chunkPos, out var target)) continue;
            if (target.ClearBlockAt(block.Cell) == 0) continue;

            // A player-built extension felled with the tree stops counting as placed
            _chunkManager.UnmarkPlayerPlaced((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z);
            _chunkManager.ChopDamage.Clear((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z);
            touchedChunks.Add(chunkPos);
            _fluidManager.ScheduleAround(block.Cell);
            min = Vector3.Min(min, block.Cell);
            max = Vector3.Max(max, block.Cell);

            var key = ((int)block.Cell.X, (int)block.Cell.Z);
            if (!lowestY.TryGetValue(key, out var lowest) || (int)block.Cell.Y < lowest)
                lowestY[key] = (int)block.Cell.Y;
        }

        if (leavesStump) LeaveStump(blockPos, stumpId, touchedChunks, lowestY, ref min, ref max);

        // One box for the whole fell, never one per cell (a 500-cell fell times a reach box
        // would be hundreds of thousands of adds): the leaves left standing beyond the
        // Chebyshev-2 sweep lose their tips
        _leafDecay.ScheduleBox(min, max);

        foreach (var chunkPos in touchedChunks)
        {
            if (_chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(_chunkManager);
        }

        // The falling copy shows at once, so the chunks that lost cells rebuild now too (nearest
        // first, capped against a hitch): left to the dirty queue behind every light-radius
        // neighbor, the standing tree stayed drawn beside its falling copy for seconds.
        foreach (var chunkPos in touchedChunks
                     .OrderBy(c => Vector3.DistanceSquared((c + new Vector3(0.5f)) * Chunk.Size, feller))
                     .Take(SimulationConfig.TreeFellSyncRemeshChunks))
            _chunkManager.ImmediateRemesh(chunkPos);

        // Sand stacked on the felled wood loses its support with it
        foreach (var block in collected)
            _falling.TryTopple(_chunkManager, _lodManager, _fluidManager,
                (int)block.Cell.X, (int)block.Cell.Y + 1, (int)block.Cell.Z);

        foreach (var ((lx, lz), ly) in lowestY)
            NotifyLodEdit(lx, ly, lz);

        // The whole canopy came down above the caps: disturb it once at the break (its reach
        // covers the crown) and rebuild every touched column so no ghost lingers at range. A
        // cactus has no canopy, so it only needs the column rebuild. A client's far LOD is the
        // server's, so it touches neither the canopy table nor its regions.
        if (!_clientMode)
        {
            if (TreeGenerator.IsTreeBlock(brokenId))
                TreeGenerator.PoisonCanopy((int)blockPos.X, (int)blockPos.Z, TreeGenerator.FellPoisonRadiusFor(brokenId));
            foreach (var ((lx, lz), _) in lowestY)
                _lodManager.MarkEditedColumn(lx, lz);
        }

        List<(Vector3 Cell, ushort Id)>? felledLeaves = null;
        foreach (var block in collected.Where(block => TreeGenerator.IsLeaf(block.Id)))
        {
            felledLeaves ??= [];
            felledLeaves.Add((block.Cell, block.Id));
        }
        if (felledLeaves != null)
            _leaves.BurstCells(felledLeaves, ParticleConfig.LeafParticleBurstFell, columns: _chunkManager.ColumnSource);

        // The tree tips away from whoever felled it, pivoting on the mined cell's base
        var away = new Vector3(
            blockPos.X + 0.5f - feller.X, 0f,
            blockPos.Z + 0.5f - feller.Z);
        var pivot = new Vector3(blockPos.X + 0.5f, blockPos.Y + (leavesStump ? 1 : 0), blockPos.Z + 0.5f);
        _toppling.Add(new TopplingTree(collected, pivot, away, drops: !creative,
            // The felled cells are already gone
            terrain: FellTerrain.Of(_chunkManager)));
        // Every client runs the same fall as a cosmetic copy (MirrorFell)
        if (_serverMode)
            PendingFells.Add(new TreeFell(pivot, away, collected));

        // A torch on the trunk, or a flower on a felled log, loses its support with the wood
        // (RemoveBlock's own pop only looks around the cut cell)
        foreach (var block in collected)
            PopUnsupportedAround(block.Cell, player);
    }

    /// <summary>
    /// Breaking a trunk's root leaves the root cell as the wood's stump block (<see cref="TreeStump"/>), overwritten in place.
    /// Joins the batch <see cref="FellWood"/> is already running: the chunk it touches goes into
    /// <paramref name="touchedChunks"/> to be remeshed, its column into <paramref name="lowestY"/> for the far LOD.
    /// </summary>
    private void LeaveStump(Vector3 root, ushort stumpId, HashSet<Vector3> touchedChunks,
        Dictionary<(int X, int Z), int> lowestY, ref Vector3 min, ref Vector3 max)
    {
        var rootChunk = VoxelCoords.ChunkPosOf(root);
        if (!_chunkManager.Chunks.TryGetValue(rootChunk, out var holder) || holder.ReplaceBlockAt(root, stumpId) == 0) return;
        _chunkManager.UnmarkPlayerPlaced((int)root.X, (int)root.Y, (int)root.Z);
        _chunkManager.ChopDamage.Clear((int)root.X, (int)root.Y, (int)root.Z);
        touchedChunks.Add(rootChunk);
        _fluidManager.ScheduleAround(root);
        min = Vector3.Min(min, root);
        max = Vector3.Max(max, root);
        lowestY[((int)root.X, (int)root.Z)] = (int)root.Y;
    }

    /// <summary>
    /// Converts the volume (the anchor's size) of <paramref name="sourceId"/> that the clicked face belongs
    /// to into the <paramref name="anchorId"/> multiblock, opening toward the player
    /// (see <see cref="MultiblockPlacement.TryFindVolume"/>). The clicked cell's chunk remeshes
    /// synchronously so the click frame already shows the structure; the rest of the touched
    /// chunks rebuild asynchronously, exactly as a felled tree's do. A source block built into the
    /// volume's interior (<see cref="Multiblock.IsInterior"/>) is handed back as a drop in front of
    /// the clicked face, since a revert leaves the interior empty. Returns whether a volume was
    /// converted.
    /// </summary>
    internal bool TryConvertMultiblock(Vector3 hitCell, Vector3 hitNormal, ushort sourceId, ushort anchorId,
        Vector3 viewDirection)
    {
        if (BlockType.ById[anchorId] is not { } anchorType) return false;
        if (!MultiblockPlacement.TryFindVolume(_chunkManager.GetBlockGlobal, sourceId, anchorType.MultiblockSize, hitCell,
                hitNormal, viewDirection, out var anchor, out var facing))
            return false;

        // A live falling cube owns its cell: never bury one inside the structure
        foreach (var (dx, dy, dz) in Multiblock.Offsets(anchorType.MultiblockSize))
        {
            if (_falling.OverlapsAny((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz))
                return false;
        }

        // A client's convert is a prediction and drops nothing; the server hands the brick back
        if (!_clientMode)
        {
            var size = anchorType.MultiblockSize;
            foreach (var (dx, dy, dz) in Multiblock.Offsets(size))
            {
                if (Multiblock.IsInterior(dx, dy, dz, size)
                    && _chunkManager.GetBlockGlobal((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz) == sourceId)
                    _dropManager.Spawn(sourceId, hitCell + hitNormal);
            }
        }

        var touchedChunks = new HashSet<Vector3>();
        Multiblock.Convert(_chunkManager, anchor, facing, anchorType, touchedChunks);
        NotifyLodEditMultiblock(anchor, anchorType);

        _chunkManager.ImmediateRemeshWithBorders(VoxelCoords.ChunkPosOf(hitCell), hitCell);
        foreach (var chunkPos in touchedChunks)
        {
            if (_chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(_chunkManager);
        }

        OnMultiblockConverted(anchor, facing, anchorType);
        // A client forwards every cell (the anchor and its parts, each with the facing and
        // offset in its state byte), so the server holds the same structure
        RaiseBlockEditedMultiblock(anchor, anchorType);
        return true;
    }

    /// <summary><see cref="RaiseBlockEdited"/> over every cell of the structure at
    /// <paramref name="anchor"/>.</summary>
    private void RaiseBlockEditedMultiblock(Vector3 anchor, BlockType anchorType)
    {
        if (BlockEdited == null)
            return;
        foreach (var (dx, dy, dz) in Multiblock.Offsets(anchorType.MultiblockSize))
            RaiseBlockEdited(anchor + new Vector3(dx, dy, dz));
    }

    /// <summary>
    /// Mining any cell of a multiblock takes the whole structure down: the other cells go
    /// back to the source block in one batch and the mined cell rolls the structure's loot when
    /// <paramref name="dropsLoot"/> (not for a creative break, and never on a client, whose break
    /// is a prediction). An orphaned cell (its anchor already blasted away) just pops on its own.
    /// </summary>
    private void RevertMultiblock(Vector3 blockPos, ushort brokenId, Chunk chunk, bool dropsLoot)
    {
        if (!Multiblock.TryResolveAnchor(_chunkManager, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z,
                out var anchor, out _, out var anchorType) || anchorType == null)
        {
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && dropsLoot)
                _dropManager.SpawnLoot(brokenId, blockPos);
            return;
        }

        var touchedChunks = new HashSet<Vector3>();
        Multiblock.Revert(_chunkManager, anchor, anchorType, blockPos, touchedChunks);
        NotifyLodEditMultiblock(anchor, anchorType);

        _chunkManager.ImmediateRemeshWithBorders(VoxelCoords.ChunkPosOf(blockPos), blockPos);
        foreach (var chunkPos in touchedChunks)
        {
            if (_chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(_chunkManager);
        }

        if (dropsLoot)
            _dropManager.SpawnLoot(brokenId, blockPos);

        OnMultiblockBroken(anchor, anchorType, blockPos);
        // The other cells went back to the source block: a client forwards them too, or
        // the server would keep invisible part cells standing (RemoveBlock reports the mined one)
        foreach (var (dx, dy, dz) in Multiblock.Offsets(anchorType.MultiblockSize))
        {
            var cell = anchor + new Vector3(dx, dy, dz);
            if (cell != blockPos)
                RaiseBlockEdited(cell);
        }
    }

    /// <summary>
    /// Mining either half of a two-cell block (a door, <see cref="TallBlock"/>): the mined cell is
    /// cleared and drops the lower half once when <paramref name="dropsLoot"/>, and the other half,
    /// if it is still there, goes through the hooks a mined cell does (fluid and leaf-decay
    /// schedules, the far LOD, the blocks it held up, a falls block above it, the client's
    /// prediction report) without dropping anything of its own.
    /// </summary>
    private void RemoveTallBlock(Vector3 blockPos, ushort brokenId, Vector3 partnerCell, ushort partnerId, Chunk chunk,
        bool dropsLoot, PlayerContext player)
    {
        if (!chunk.RemoveBlockAt(blockPos, _chunkManager)) return;
        if (dropsLoot)
            _dropManager.SpawnLoot(TallBlock.LowerOf(brokenId), blockPos);

        int px = (int)partnerCell.X, py = (int)partnerCell.Y, pz = (int)partnerCell.Z;
        if (!_chunkManager.TryGetCell(px, py, pz, out var id, out _) || id != partnerId) return;
        if (_chunkManager.ChunkAt(px, py, pz) is not { } partnerChunk
            || !partnerChunk.RemoveBlockAt(partnerCell, _chunkManager)) return;
        _fluidManager.ScheduleAround(partnerCell);
        _leafDecay.ScheduleAround(partnerCell);
        NotifyLodEdit(px, py, pz);
        PopUnsupportedAround(partnerCell, player);
        if (!_clientMode)
            _falling.TryTopple(_chunkManager, _lodManager, _fluidManager, px, py + 1, pz);
        RaiseBlockEdited(partnerCell);
    }

    /// <summary>Runs right after a structure went up, so the managers that own its behavior
    /// can start tracking it.</summary>
    private void OnMultiblockConverted(Vector3 anchor, int facing, BlockType anchorType)
    {
        if (anchorType.Kiln != null)
            _kilns.Ensure(anchor, facing, anchorType.Id);
        if (anchorType.Bloomery != null)
            _world.Smithing.Bloomeries.Ensure(anchor, facing, anchorType.Id);
    }

    /// <summary>Runs right after a structure came down, so the managers that owned it can hand
    /// back whatever it held. <paramref name="blockPos"/> is the mined cell, which is where its
    /// contents drop.</summary>
    private void OnMultiblockBroken(Vector3 anchor, BlockType anchorType, Vector3 blockPos)
    {
        // A client's kiln is a mirror of the server's: it forgets the structure but drops nothing
        if (anchorType.Kiln != null)
            _kilns.NotifyBlockRemoved(anchor, blockPos, _clientMode ? null : _dropManager);
        if (anchorType.Bloomery != null)
            _world.Smithing.Bloomeries.NotifyBlockRemoved(anchor, blockPos, _clientMode ? null : _dropManager);
    }

    // Scratch for ThudTree: the landed blocks, split into canopy and trunk
    private readonly List<TopplingTree.FellBlock> _thudLanded = [];
    private readonly List<(Vector3 Cell, ushort Id)> _thudLeaves = [];
    private readonly List<Vector3> _thudWood = [];

    /// <summary>
    /// A felled tree just swung flat: the camera shakes by its distance to the landed trunk (harder
    /// the more wood fell, <see cref="ShakeFalloff"/>), the landed canopy bursts leaves
    /// (<see cref="LeafParticleSystem.BurstCells"/>) and the trunk kicks the ground's dust up
    /// (<see cref="GroundDust.TreeThud"/>). Cosmetic: singleplayer.
    /// </summary>
    private void ThudTree(TopplingTree tree)
    {
        _thudLanded.Clear();
        _thudLeaves.Clear();
        _thudWood.Clear();
        tree.GatherLanded(_thudLanded);
        var center = Vector3.Zero;
        foreach (var block in _thudLanded)
        {
            if (TreeGenerator.IsLeaf(block.Id))
            {
                _thudLeaves.Add((block.Cell, block.Id));
                continue;
            }
            _thudWood.Add(block.Cell);
            center += block.Cell;
        }

        _leaves.BurstCells(_thudLeaves, ParticleConfig.LeafParticleBurstThud, columns: _chunkManager.ColumnSource);
        GroundDust.TreeThud(_thudWood, _chunkManager, _debris);
        if (_thudWood.Count == 0) return;
        center = center / _thudWood.Count + new Vector3(0.5f);
        var strength = JuiceConfig.TreeThudShakeStrength
                       * MathUtils.Clamp01(_thudWood.Count / (float)JuiceConfig.TreeThudFullWoodCells);
        Camera.AddShake(ShakeFalloff.Trauma(strength, JuiceConfig.TreeThudShakeNearBlocks,
            JuiceConfig.TreeThudShakeRangeBlocks, Vector3.Distance(Camera.Position, center)));
    }

    /// <summary>Swings falling trees, then pops their wood out as item drops once rested.</summary>
    /// <summary>
    /// Hurts every player and mob the falling <paramref name="tree"/> is hitting (see
    /// <see cref="TopplingTree.TryStrike"/>): damage by the speed of the wood, a shove along its motion.
    /// </summary>
    private void StrikeWithTree(TopplingTree tree)
    {
        if (_serverMode)
        {
            foreach (var player in _world.ServerPlayers)
                StrikePlayer(tree, player);
        }
        else
        {
            StrikePlayer(tree, _world.Camera);
        }

        foreach (var mob in _world.Mobs)
        {
            if (mob.IsDying) continue;
            var half = new Vector3(mob.BodyHalfExtent, mob.BodyHalfHeight, mob.BodyHalfExtent);
            if (!tree.TryStrike(mob, mob.Position - half, mob.Position + half, out var strike)) continue;
            _world.Strikes.StrikeMob(mob, TopplingTree.StrikeDamage(strike.Speed), mob.Position - strike.Direction,
                shoveSpeed: SimulationConfig.TreeHitShoveSpeed);
        }
    }

    private static void StrikePlayer(TopplingTree tree, IMobTarget player)
    {
        if (player.IsImmune || player.IsDead) return;
        var min = player.Eye - new Vector3(PlayerPhysics.PlayerRadius, Camera.EyeHeight, PlayerPhysics.PlayerRadius);
        var max = min + new Vector3(2f * PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight, 2f * PlayerPhysics.PlayerRadius);
        if (!tree.TryStrike(player, min, max, out var strike)) return;
        player.TakeHit(TopplingTree.StrikeDamage(strike.Speed), HitKind.Area, strike.Direction, SimulationConfig.TreeHitShoveSpeed,
            SimulationConfig.TreeHitShoveLift, "a falling tree");
    }

    /// <summary>
    /// A client's copy of a tree the server felled (<see cref="Networking.NetMessage.TreeFelled"/>): the same blocks falling from the
    /// same pivot the same way, against this side's mirrored terrain. Cosmetic only: it drops nothing and hurts no one
    /// (<see cref="UpdateToppling"/> skips both in client mode); the cells it took and the loot it rolls are the server's.
    /// </summary>
    internal void MirrorFell(in TreeFell fell)
    {
        if (!_clientMode || fell.Blocks.Count == 0) return;
        List<(Vector3 Cell, ushort Id)>? felledLeaves = null;
        foreach (var block in fell.Blocks.Where(block => TreeGenerator.IsLeaf(block.Id)))
        {
            felledLeaves ??= [];
            felledLeaves.Add((block.Cell, block.Id));
        }
        if (felledLeaves != null)
            _leaves.BurstCells(felledLeaves, ParticleConfig.LeafParticleBurstFell, columns: _chunkManager.ColumnSource);
        _toppling.Add(new TopplingTree(fell.Blocks, fell.Pivot, fell.Away, drops: false, terrain: FellTerrain.Of(_chunkManager)));
    }

    internal void UpdateToppling(float deltaTime)
    {
        for (var i = _toppling.Count - 1; i >= 0; i--)
        {
            var tree = _toppling[i];
            tree.Update(deltaTime);
            // A client's mobs and body are mirrors: only the authoritative simulation hurts
            if (!_clientMode)
                StrikeWithTree(tree);
            // The moment it hits the ground: cosmetic, so a server's trees land in silence
            if (tree.TryTakeLanding() && !_serverMode)
                ThudTree(tree);
            if (!tree.IsDone) continue;

            foreach (var (id, cell) in tree.TakeDrops())
                _dropManager.Spawn(id, cell);

            tree.Dispose();
            _toppling.RemoveAt(i);
        }
    }

    /// <summary>
    /// Reports a player-driven edit of <paramref name="cell"/> through <see cref="World.BlockEdited"/>
    /// with the id and state the cell holds now, so a multiplayer client tags it as part of the
    /// prediction its next intent carries, whatever path made it. Nothing is subscribed in
    /// singleplayer or on a server.
    /// </summary>
    internal void RaiseBlockEdited(Vector3 cell)
    {
        if (BlockEdited is not { } edited)
            return;
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        edited(x, y, z, _chunkManager.GetBlockGlobal(x, y, z), _chunkManager.GetStateGlobal(x, y, z));
    }

    /// <summary>
    /// Keeps the far LOD on the current terrain after the cell (x, y, z) was edited: records the
    /// column's new surface (or its sub-surface removal cap) through
    /// <see cref="LodSurface.RecordEdit"/> and rebuilds the regions that sample the column on
    /// every level when it moved. Main thread only, called after the edit. A no-op on a client.
    /// </summary>
    internal void NotifyLodEdit(int x, int y, int z)
    {
        // A client's far LOD is the server's, streamed as finished regions through LodNetCodec:
        // LodSurface, LodColumnCaps and TreeCanopy.CanopyDisturbed are worldgen-side
        // tables a client must never touch.
        if (_clientMode) return;
        if (LodSurface.RecordEdit(_chunkManager, x, y, z))
            _lodManager.MarkEditedColumn(x, z);
    }

    /// <summary>
    /// Pops every support-fragile block the emptied cell (x, y, z) was holding up, for a writer that
    /// cleared the cell itself (the battle tower's <c>TowerBlockWriter</c>). The pops run for the local
    /// player's context, so they roll loot only while it is not creative. Known gap: a dedicated server's
    /// camera hovers in creative, so a pop beside a cell it clears there drops nothing. Main thread only.
    /// </summary>
    internal void PopUnsupportedAt(int x, int y, int z) =>
        PopUnsupportedAround(new Vector3(x, y, z), _world.LocalPlayer.LocalContext());

    /// <summary>Runs <see cref="NotifyLodEdit"/> over every cell of the structure at
    /// <paramref name="anchor"/>, after a convert or a revert rewrote them.</summary>
    private void NotifyLodEditMultiblock(Vector3 anchor, BlockType anchorType)
    {
        foreach (var (dx, dy, dz) in Multiblock.Offsets(anchorType.MultiblockSize))
            NotifyLodEdit((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz);
    }
}
