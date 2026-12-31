using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Audio.Ambient;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Entities;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.WorkStations;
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
/// edit hooks the other paths share (the support pops and a client's prediction report), each
/// keeping the fluid, leaf-decay and gravity hooks in their order. The far LOD needs no hook: the
/// raw write's <c>Chunk.MarkModified</c> reports the chunk to the LOD scanner. Owned by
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
    private readonly LeafParticleSystem _leaves;
    private readonly FallingBlockManager _falling;
    private readonly List<TopplingTree> _toppling;
    private readonly bool _clientMode;
    private readonly bool _serverMode;

    /// <summary>The trees this server felled since the last pump, which <see cref="Networking.ServerSide.ServerBroadcasts"/>
    /// sends to every client and clears; always empty off a server.</summary>
    internal List<TreeFell> PendingFells { get; } = [];

    /// <summary>Holds a fell's chunks on the standing tree's mesh until its falling copy can be drawn; a multiplayer
    /// client's cell updates hold through it too (<see cref="Interaction.FellRemesh.HoldForFell"/>).</summary>
    internal FellRemesh FellRemesh { get; }

    private bool IsPlaying => _world.IsPlaying;
    private Camera Camera => _world.Camera;
    private Action<int, int, int, ushort, byte>? BlockEdited => _world.Intents.BlockEdited;

    internal BlockEditor(World world, ChunkManager chunkManager, BlockDebrisSystem debris, DropManager dropManager,
        WorldStations stations, FluidManager fluidManager, LeafDecayManager leafDecay, LeafParticleSystem leaves,
        FallingBlockManager falling, List<TopplingTree> toppling, bool clientMode, bool serverMode)
    {
        _world = world;
        _chunkManager = chunkManager;
        _debris = debris;
        _dropManager = dropManager;
        _campfires = stations.Campfires;
        _querns = stations.Querns;
        _kilns = stations.Kilns;
        _casting = stations.Casting;
        _fluidManager = fluidManager;
        _leafDecay = leafDecay;
        _leaves = leaves;
        _falling = falling;
        _toppling = toppling;
        FellRemesh = new FellRemesh(chunkManager);
        _clientMode = clientMode;
        _serverMode = serverMode;
    }

    /// <summary>
    /// Breaks the block in <paramref name="cell"/> for <paramref name="player"/> with every
    /// consequence a local break has (<see cref="RemoveBlock"/>): wood fells what it held up, any
    /// cell of a multiblock reverts the structure, loot drops unless the player is creative, a
    /// station hands back what it held, fragile blocks above pop and sand above topples, and the
    /// fluid and leaf-decay hooks run. A server calls it once a player's mining
    /// was judged complete. Returns whether the cell was cleared; false for an unloaded chunk, air,
    /// a fluid or an unbreakable block (never mined), or while the world is not playing.
    /// </summary>
    /// <param name="predicted">False when <paramref name="player"/>'s client did not show the break itself, so it
    /// hears the sound too (<see cref="RemoveBlock"/>).</param>
    internal bool BreakBlockFor(PlayerContext player, Vector3 cell, bool predicted = true)
    {
        if (!IsPlaying) return false;
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (!_chunkManager.TryGetCell(x, y, z, out var id, out _) || id == 0 || BlockType.IsFluid(id)
            || _chunkManager.IsUnbreakableAt(id, x, y, z))
            return false;
        RemoveBlock(cell, player, predicted: predicted);
        _world.Populations.MakeNoise(cell, TRexConfig.BreakNoiseBlocks);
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
    /// <param name="pickedUp">Whether what the block was worth is already in a hand (a stand picked up, the last wedge cut
    /// off a wheel): it goes whole, with no pieces, drop or break sound.</param>
    /// <param name="predicted">Whether <paramref name="player"/>'s own client already showed (and sounded) this
    /// break, as it does for its own mining; false for a break the world made on their behalf (a burst egg sac).</param>
    /// <param name="burnt">Whether a fire took the block (<c>WorldFireHost</c>): the block itself drops nothing
    /// and leaves no stump, chips or break sound (the fire leaves its ash), while everything a break sets off still
    /// runs, so what it held up fells, pops and topples and what it held spills.</param>
    internal void RemoveBlock(Vector3 blockPos, PlayerContext player, bool pickedUp = false, bool predicted = true,
        bool burnt = false)
    {
        // One mesh per touched chunk for the break and everything it pops (a hanging vine's whole strand), not one per cell
        using var remeshBatch = _chunkManager.BatchRemesh();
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
        if (_chunkManager.IsUnbreakableAt(brokenId, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z)) return;

        if (!pickedUp && !burnt)
            _world.Particles.Crumbles.Break(blockPos, brokenId, brokenState, player.Eye);
        // The break's own pop, on top of the last mining hit; the breaking player's client already played its prediction
        if (!pickedUp && !burnt && BlockType.BreakSfxOf(brokenId) is { } breakSfx)
            _world.Sounds.PlayAt(breakSfx, blockPos + new Vector3(0.5f), predicted ? player.PlayerId : 0);

        // Creative breaks drop nothing, but trees still fall. A client rolls no loot at all: what
        // a break drops is the server's, and reaches the client as drops it can pick up.
        var creative = player.IsCreative;
        var dropsLoot = !creative && !_clientMode && !burnt && !pickedUp;
        // Stations hand back what they held only where they really run
        var stationDrops = _clientMode ? null : _dropManager;

        // A mined wood block fells whatever it was holding up instead of dropping one
        // block (see FellWood): a trunk cut drops the crown, a branch cut only its children.
        // A multiplayer client fells nothing itself: it clears the cut cell like any other block
        // and forwards it, and what the server makes of the cut arrives in its broadcast.
        if (BlockType.IsTreeWood(brokenId) && !_clientMode)
            FellWood(blockPos, brokenId, brokenState, chunk, creative, player.Eye, player, burnt);
        // Mining any cell of a multiblock takes the whole structure apart instead of leaving
        // invisible part cells standing (see RevertMultiblock)
        else if (Multiblock.IsMultiblockCell(brokenId))
            RevertMultiblock(blockPos, brokenId, brokenState, chunk, dropsLoot);
        // Either half of a door takes the other down with it and drops the door once (see
        // RemoveTallBlock)
        else if (TallBlock.TryGetPartner(brokenId, brokenState, blockPos, out var partnerCell, out var partnerId))
            RemoveTallBlock(blockPos, brokenId, brokenState, partnerCell, partnerId, chunk, dropsLoot, player);
        // Any cell of a big wheel takes the whole wheel down and drops it once
        else if (WheelShape.IsWheelCell(brokenId))
            _world.Wheels.TakeDown(blockPos, brokenId, brokenState, dropsLoot, player);
        // Everything else rolls its loot table, but only once a block was actually cleared
        else if (Simulation.Lanterns.LanternState.IsLantern(brokenId))
        {
            var stack = !_clientMode ? _world.Stations.Lanterns.Open(_chunkManager, blockPos.BlockCell()) : null;
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && !_clientMode)
            {
                _world.Stations.Lanterns.Take(blockPos.BlockCell());
                if (!pickedUp && stack != null)
                    _dropManager.SpawnInstance(stack, blockPos + new Vector3(.5f));
            }
        }
        // A standing crucible or bucket hands the vessel back with what it holds, even in creative (it is not loot)
        else if (Simulation.Crucibles.StandingCrucibleManager.IsStand(brokenId))
        {
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && !_clientMode)
            {
                var vessel = _world.Stations.StandingCrucibles.Take(blockPos.BlockCell(), brokenId);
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
                _world.Stations.IngotPiles.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, stationDrops);
            if (!_clientMode && Simulation.Building.BuildingSiteManager.IsSite(brokenId))
                _world.Stations.Sites.NotifyBlockRemoved(blockPos.BlockCell(), _dropManager);
            if (!_clientMode && BlockType.ById[brokenId] is { IsSign: true })
                _world.Stations.Signs.NotifyBlockRemoved(blockPos.BlockCell());
            if (BlockType.ById[brokenId]?.HandStation != null)
                _querns.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, stationDrops);
            // A barrel keeps everything in it, however it goes and even in creative: what it holds is not loot
            if (BlockType.ById[brokenId]?.Barrel != null)
                _world.Stations.Smithing.Barrels.NotifyBlockRemoved(blockPos, stationDrops);
            // A broken chest spills what it holds (a ruin chest nobody opened rolls its loot first)
            if (BlockType.ById[brokenId]?.Chest is { } chest)
                _world.Stations.Chests.NotifyBlockRemoved((int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, chest, brokenState,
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
            RemoveBlock(blockPos - Vector3.UnitY, player, predicted: predicted);

        // A mined waystone (either half: the pair came down together above) stays in its discoverers' lists, marked
        // lost once under its lower half's cell. A client keeps no registry; the server's answer to the break decides.
        if (!_clientMode && BlockIdAt(blockPos) == 0
            && WaystoneManager.TryGetWaystoneCell(brokenId, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z, out var waystone))
            _world.Waystones.Registry.NotifyBlockRemoved(waystone.X, waystone.Y, waystone.Z);

        // An egg sac hatches its spiders where it stood, however it broke (a blow, a body landing on it, a passer-by
        // bursting it); a client hatches nothing, the server's spiders reach it as mobs
        if (!_clientMode && BlockIdAt(blockPos) == 0 && BlockType.ById[brokenId]?.Hatch is { } hatch)
            _world.Landmarks.Dens?.Hatch(blockPos, hatch);

        // A broken nest's wasps come out after whoever broke it; a client is sent them
        if (!_clientMode && BlockIdAt(blockPos) == 0) _world.Landmarks.WaspNests?.Hit(blockPos, brokenId, player.Eye);

        // Mined earth now and then turns up a worm (a block whose file says `worms`); a client turns up nothing, the
        // server's worm reaches it as a mob
        if (!_clientMode && BlockIdAt(blockPos) == 0 && BlockType.ById[brokenId] is { Worms: true })
            _world.Director.TurnUpWorm(blockPos);

        // Water beside or above the hole pours into it on the next fluid tick
        _fluidManager.ScheduleAround(blockPos);
        // Leaves fed by a mined tip, and wood whose parent this was, re-derive on the next decay tick
        _leafDecay.ScheduleAround(blockPos);

        if (TreeGenerator.IsTreeBlock(brokenId))
            _leaves.Burst(blockPos, brokenId, ParticleConfig.LeafParticleBurstMined, columns: _chunkManager.ColumnSource);

        // Pebbles, torches and their kind need the block holding them up: pop whatever the break
        // held (the block right above, a wall torch on a side). This routes through the normal
        // break path, so it rolls its loot; its own check then no-ops on air, so the recursion
        // always terminates.
        PopUnsupportedAround(blockPos, player);

        // Sand and its kind need the block under them too, but they topple into a falling
        // cube instead of popping: the one above the break comes down with its column, and those
        // hanging beside it follow, each waking its own neighbors. A client simulates no falling
        // blocks: the server topples them and broadcasts the cells.
        if (!_clientMode)
            _falling.Disturb(_chunkManager, _fluidManager, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z);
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
    internal void PopUnsupportedAround(Vector3 holder, PlayerContext player)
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
    /// (same pattern as a blast), and launches a toppling entity that drops its blocks
    /// once it has lain still. Player-placed (detached) logs are not trees: they pop out as a
    /// plain drop with no entity and no animation. A lone block with no children just drops
    /// as-is. A creative break (<paramref name="creative"/>) still topples, but drops nothing.
    /// The tree tips away from <paramref name="feller"/>, the eye of whoever cut it, and anything
    /// the felled cells held up (a torch on the trunk) pops for <paramref name="player"/>. A <paramref name="burnt"/>
    /// cut cell is gone: it neither drops, nor stays as a stump, nor falls with what it held up.
    /// </summary>
    private void FellWood(Vector3 blockPos, ushort brokenId, byte brokenState, Chunk chunk, bool creative,
        Vector3 feller, PlayerContext player, bool burnt)
    {
        var cutDrops = !creative && !burnt;
        var x = (int)blockPos.X;
        var y = (int)blockPos.Y;
        var z = (int)blockPos.Z;

        // Player-built logs never topple: no entity, no animation, just a drop.
        // RemoveBlockAt remeshes, so unlike the batch paths below nothing lingers.
        if (WoodState.IsDetached(brokenState) || _chunkManager.IsPlayerPlaced(x, y, z))
        {
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && cutDrops)
                _dropManager.SpawnLoot(brokenId, blockPos, state: brokenState);
            _fluidManager.ScheduleAround(blockPos);
            _leafDecay.ScheduleAround(blockPos);
            return;
        }

        var collected = TopplingTree.Collect(_chunkManager, blockPos, brokenId, brokenState);
        var leavesStump = TreeStump.TryFind(brokenId, brokenState, out var stumpId) && !burnt;
        if (collected.Count < 2 && leavesStump)
        {
            // A trunk with nothing above its root: the root itself becomes the stump
            var lone = new HashSet<Vector3>();
            var loneMin = blockPos;
            var loneMax = blockPos;
            LeaveStump(blockPos, stumpId, lone, ref loneMin, ref loneMax);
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
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && cutDrops)
                _dropManager.SpawnLoot(brokenId, blockPos, state: brokenState);
            _fluidManager.ScheduleAround(blockPos);
            _leafDecay.ScheduleAround(blockPos);
            return;
        }

        // The root stays behind as the stump, so it does not fall with the tree
        if (leavesStump) collected.RemoveAll(block => block.Cell == blockPos);

        var touchedChunks = new HashSet<Vector3>();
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
        }

        if (leavesStump) LeaveStump(blockPos, stumpId, touchedChunks, ref min, ref max);
        // The burnt cell was cleared with the rest and is not part of what falls
        if (burnt) collected.RemoveAll(block => block.Cell == blockPos);

        // One box for the whole fell, never one per cell (a 500-cell fell times a reach box
        // would be hundreds of thousands of adds): the leaves left standing beyond the
        // Chebyshev-2 sweep lose their tips
        _leafDecay.ScheduleBox(min, max);

        // Sand stacked on the felled wood loses its support with it
        foreach (var block in collected)
            _falling.Disturb(_chunkManager, _fluidManager, (int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z);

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
        var tree = new TopplingTree(collected, pivot, away, drops: !creative,
            // The felled cells are already gone
            terrain: FellTerrain.Of(_chunkManager), meshed: !_serverMode);
        _toppling.Add(tree);
        // The chunks that lost cells rebuild once the falling copy can be drawn, so the tree never blinks out
        var fell = new TreeFell(pivot, away, collected);
        FellRemesh.After(tree, fell, touchedChunks);
        // Every client runs the same fall as a cosmetic copy (MirrorFell)
        if (_serverMode)
            PendingFells.Add(fell);

        // A torch on the trunk, or a flower on a felled log, loses its support with the wood
        // (RemoveBlock's own pop only looks around the cut cell)
        foreach (var block in collected)
            PopUnsupportedAround(block.Cell, player);
    }

    /// <summary>
    /// Breaking a trunk's root leaves the root cell as the wood's stump block (<see cref="TreeStump"/>), overwritten in place.
    /// Joins the batch <see cref="FellWood"/> is already running: the chunk it touches goes into
    /// <paramref name="touchedChunks"/> to be remeshed.
    /// </summary>
    private void LeaveStump(Vector3 root, ushort stumpId, HashSet<Vector3> touchedChunks, ref Vector3 min, ref Vector3 max)
    {
        var rootChunk = VoxelCoords.ChunkPosOf(root);
        if (!_chunkManager.Chunks.TryGetValue(rootChunk, out var holder) || holder.ReplaceBlockAt(root, stumpId) == 0) return;
        _chunkManager.UnmarkPlayerPlaced((int)root.X, (int)root.Y, (int)root.Z);
        _chunkManager.ChopDamage.Clear((int)root.X, (int)root.Y, (int)root.Z);
        touchedChunks.Add(rootChunk);
        _fluidManager.ScheduleAround(root);
        min = Vector3.Min(min, root);
        max = Vector3.Max(max, root);
    }

    /// <summary>
    /// Converts the build of <paramref name="anchorType"/>'s pattern that the clicked face belongs
    /// to into that multiblock, opening toward the player
    /// (see <see cref="MultiblockPlacement.TryFindVolume"/>). The clicked cell's chunk remeshes
    /// synchronously so the click frame already shows the structure; the rest of the touched
    /// chunks rebuild asynchronously, exactly as a felled tree's do. A block built into the inside of a cube
    /// (<see cref="MultiblockPattern.Cell.Optional"/>) is handed back as a drop in front of
    /// the clicked face, since a revert leaves the inside empty. Returns whether a build was
    /// converted.
    /// </summary>
    internal bool TryConvertMultiblock(Vector3 hitCell, Vector3 hitNormal, BlockType anchorType, Vector3 viewDirection)
    {
        if (anchorType.Multiblock is not { } pattern
            || !MultiblockPlacement.TryFindVolume(_chunkManager.GetBlockGlobal, pattern, hitCell, hitNormal, viewDirection,
                out var anchor, out var facing))
            return false;

        // A live falling cube owns its cell: never bury one inside the structure
        foreach (var cell in pattern.CellsAt(facing))
        {
            if (_falling.OverlapsAny((int)anchor.X + cell.X, (int)anchor.Y + cell.Y, (int)anchor.Z + cell.Z))
                return false;
        }

        if (anchorType.Pedestal != null && !_world.Stations.Pedestals.HasRoom(anchorType, anchor, facing,
                (x, y, z) => _falling.OverlapsAny(x, y, z) || _world.Railway.KeepsFree(x, y, z)))
        {
            if (!_serverMode) _world.Hud.Toast.Show("The space over the pedestal must be empty");
            return false;
        }

        // A client's convert is a prediction and drops nothing; the server hands the brick back
        if (!_clientMode)
        {
            foreach (var cell in pattern.CellsAt(facing))
            {
                if (cell.Cell.Optional
                    && _chunkManager.GetBlockGlobal((int)anchor.X + cell.X, (int)anchor.Y + cell.Y, (int)anchor.Z + cell.Z) == cell.Cell.Id)
                    _dropManager.Spawn(cell.Cell.Id, hitCell + hitNormal);
            }
        }

        var touchedChunks = new HashSet<Vector3>();
        Multiblock.Convert(_chunkManager, anchor, facing, anchorType, touchedChunks);

        _chunkManager.ImmediateRemeshWithBorders(VoxelCoords.ChunkPosOf(hitCell), hitCell);
        foreach (var chunkPos in touchedChunks)
        {
            if (_chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(_chunkManager);
        }

        OnMultiblockConverted(anchor, facing, anchorType);
        // A client forwards every cell (the anchor and its parts, each with the facing and
        // offset in its state byte), so the server holds the same structure
        foreach (var cell in pattern.CellsAt(facing))
            RaiseBlockEdited(anchor + cell.Offset);
        return true;
    }

    /// <summary>
    /// Mining any cell of a multiblock takes the whole structure down: the other cells go
    /// back to their own blocks in one batch and the mined cell rolls the structure's loot (the block the cell was
    /// built from, for a structure without a loot table) when <paramref name="dropsLoot"/> (not for a creative break, and never on a client, whose break
    /// is a prediction). An orphaned cell (its anchor already blasted away) just pops on its own.
    /// </summary>
    private void RevertMultiblock(Vector3 blockPos, ushort brokenId, byte brokenState, Chunk chunk, bool dropsLoot)
    {
        if (!Multiblock.TryResolveAnchor(_chunkManager, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z,
                out var anchor, out var facing, out var anchorType) || anchorType == null)
        {
            if (chunk.RemoveBlockAt(blockPos, _chunkManager) && dropsLoot)
                _dropManager.SpawnLoot(brokenId, blockPos, state: brokenState);
            return;
        }

        var touchedChunks = new HashSet<Vector3>();
        Multiblock.Revert(_chunkManager, anchor, facing, anchorType, blockPos, touchedChunks);

        _chunkManager.ImmediateRemeshWithBorders(VoxelCoords.ChunkPosOf(blockPos), blockPos);
        foreach (var chunkPos in touchedChunks)
        {
            if (_chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(_chunkManager);
        }

        if (dropsLoot)
        {
            _dropManager.SpawnLoot(brokenId, blockPos, state: brokenState);
            _dropManager.SpawnFitting(anchorType.Id, blockPos);
        }

        OnMultiblockBroken(anchor, facing, anchorType, blockPos);
        // The other cells went back to their blocks: a client forwards them too, or
        // the server would keep invisible part cells standing (RemoveBlock reports the mined one)
        foreach (var placed in anchorType.Multiblock!.CellsAt(facing))
        {
            var cell = anchor + placed.Offset;
            if (cell != blockPos)
                RaiseBlockEdited(cell);
        }
    }

    /// <summary>
    /// Mining either half of a two-cell block (a door, <see cref="TallBlock"/>): the mined cell is
    /// cleared and drops the lower half once when <paramref name="dropsLoot"/> (with the upgrades the shared
    /// <paramref name="brokenState"/> says a workbench carries; an upper or side half left alone drops nothing,
    /// <see cref="TallBlock.DropsWhenBroken"/>), and the other half,
    /// if it is still there, goes through the hooks a mined cell does (fluid and leaf-decay
    /// schedules, the blocks it held up, a falls block above it, the client's
    /// prediction report) without dropping anything of its own.
    /// </summary>
    private void RemoveTallBlock(Vector3 blockPos, ushort brokenId, byte brokenState, Vector3 partnerCell, ushort partnerId,
        Chunk chunk, bool dropsLoot, PlayerContext player)
    {
        int px = (int)partnerCell.X, py = (int)partnerCell.Y, pz = (int)partnerCell.Z;
        var partnerPresent = _chunkManager.TryGetCell(px, py, pz, out var id, out _) && id == partnerId;
        if (!chunk.RemoveBlockAt(blockPos, _chunkManager)) return;
        if (dropsLoot && TallBlock.DropsWhenBroken(brokenId, partnerPresent))
            _dropManager.SpawnLoot(TallBlock.LowerOf(brokenId), blockPos, state: brokenState);

        if (!partnerPresent) return;
        if (_chunkManager.ChunkAt(px, py, pz) is not { } partnerChunk
            || !partnerChunk.RemoveBlockAt(partnerCell, _chunkManager)) return;
        _fluidManager.ScheduleAround(partnerCell);
        _leafDecay.ScheduleAround(partnerCell);
        PopUnsupportedAround(partnerCell, player);
        if (!_clientMode)
            _falling.Disturb(_chunkManager, _fluidManager, px, py, pz);
        RaiseBlockEdited(partnerCell);
    }

    /// <summary>Runs right after a structure went up, so the managers that own its behavior
    /// can start tracking it.</summary>
    private void OnMultiblockConverted(Vector3 anchor, int facing, BlockType anchorType)
    {
        if (anchorType.Kiln != null)
            _kilns.Ensure(anchor, facing, anchorType.Id);
        if (anchorType.Bloomery != null)
            _world.Stations.Smithing.Bloomeries.Ensure(anchor, facing, anchorType.Id);
        if (anchorType.CokeOven != null)
            _world.Stations.Smithing.CokeOvens.Ensure(anchor, facing, anchorType.Id);
        // A client is sent the space's cells
        if (anchorType.Pedestal != null && !_clientMode)
            _world.Stations.Pedestals.Raise(anchorType, anchor, facing);
    }

    /// <summary>Runs right after a structure came down, so the managers that owned it can hand
    /// back whatever it held. <paramref name="blockPos"/> is the mined cell, which is where its
    /// contents drop.</summary>
    private void OnMultiblockBroken(Vector3 anchor, int facing, BlockType anchorType, Vector3 blockPos)
    {
        // A client's kiln is a mirror of the server's: it forgets the structure but drops nothing
        if (anchorType.Kiln != null)
            _kilns.NotifyBlockRemoved(anchor, blockPos, _clientMode ? null : _dropManager);
        if (anchorType.Bloomery != null)
            _world.Stations.Smithing.Bloomeries.NotifyBlockRemoved(anchor, blockPos, _clientMode ? null : _dropManager);
        if (anchorType.CokeOven != null)
            _world.Stations.Smithing.CokeOvens.NotifyBlockRemoved(anchor, blockPos, _clientMode ? null : _dropManager);
        if (anchorType.Pedestal != null && !_clientMode)
            _world.Stations.Pedestals.TakeDown(anchorType, anchor, facing, _dropManager, blockPos);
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
        var size = MathUtils.Clamp01(_thudWood.Count / (float)JuiceConfig.TreeThudFullWoodCells);
        FellSounds.Play(_world.Sounds, SfxLibrary.TreeCrashGroup, center, FellSounds.SizeOf(_thudWood.Count));
        var strength = JuiceConfig.TreeThudShakeStrength * size;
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
        var tree = new TopplingTree(fell.Blocks, fell.Pivot, fell.Away, drops: false, terrain: FellTerrain.Of(_chunkManager),
            meshed: true);
        _toppling.Add(tree);
        // The fell's cells reach this client as cell updates, before or after this message: either way their chunks
        // stay on the standing tree's mesh until this copy can be drawn
        var chunks = new HashSet<Vector3>();
        foreach (var block in fell.Blocks)
            chunks.Add(VoxelCoords.ChunkPosOf(block.Cell));
        FellRemesh.After(tree, fell, chunks);
    }

    internal void UpdateToppling(float deltaTime)
    {
        // Shows the trees whose chunks are rebuilt too; the others take in the meshes of their breaks
        FellRemesh.Update(deltaTime);
        foreach (var tree in _toppling)
            if (!FellRemesh.IsWaiting(tree)) tree.PollMeshes();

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

            foreach (var (id, cell, count) in DropManager.PilesWithin(tree.TakeDrops(), SimulationConfig.FellPileReachBlocks))
                _dropManager.Spawn(id, cell, count);

            tree.Dispose();
            _toppling.RemoveAt(i);
        }
    }

    /// <summary>
    /// Reports a player-driven edit of <paramref name="cell"/> through <see cref="Networking.Client.ClientIntents.BlockEdited"/>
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
    /// Pops every support-fragile block the emptied cell (x, y, z) was holding up, for a writer that
    /// cleared the cell itself (the battle tower's <c>TowerBlockWriter</c>). The pops run for the local
    /// player's context, so they roll loot only while it is not creative. Known gap: a dedicated server's
    /// camera hovers in creative, so a pop beside a cell it clears there drops nothing. Main thread only.
    /// </summary>
    internal void PopUnsupportedAt(int x, int y, int z) =>
        PopUnsupportedAround(new Vector3(x, y, z), _world.LocalPlayer.LocalContext());
}
