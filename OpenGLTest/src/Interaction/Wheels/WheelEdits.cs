using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;

namespace VoxelEngine.Interaction.Wheels;

/// <summary>
/// The edit paths of the big wheels (<see cref="WheelShape"/>): a placement fills the hub's cell and the eight round it or
/// is refused, breaking any cell takes the whole wheel down, and a sweep on the authoritative side makes every hub whole
/// again: one with no rim at all (a wheel from before it was three blocks across, or one a scenario set down) grows its rim
/// where there is room and drops as its item where there is none, and what a raw writer left of a wheel comes down. The
/// water in a cell stays in it either way (<see cref="WheelCells.Standing"/>, <c>Chunk.ClearCell</c>). Every write runs the
/// edit hooks of a block edit. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WheelEdits(World world, ChunkManager chunks, FallingBlockManager falling, FluidManager fluids,
    LeafDecayManager leafDecay, DropManager drops, bool clientMode, bool serverMode)
{
    private const string NoRoomText = "A water wheel needs 3 by 3 free blocks";
    private const string InTheWayText = "Something stands in the wheel's way";

    // What keeps a wheel out of a cell: the cell's own block or track, for good, or a body that will move on
    private enum Obstacle { None, Block, Body }

    private float _sweepClock;
    private BlockIdMask? _wheelIds;

    private BlockIdMask WheelIds => _wheelIds ??= new BlockIdMask(BlockIds());

    private static IEnumerable<ushort> BlockIds()
    {
        foreach (var id in BlockType.Types.Keys)
            if (WheelShape.IsWheelCell(id))
                yield return id;
    }

    /// <summary>
    /// Places the wheel <paramref name="hubId"/> with its hub in <paramref name="hubCell"/>, turned as
    /// <paramref name="state"/> says, or refuses it whole and tells the local player why.
    /// </summary>
    internal bool TryPlace(Vector3 hubCell, ushort hubId, byte state)
    {
        var worst = Obstacle.None;
        foreach (var (cell, id, _) in CellsOf(hubCell.BlockCell(), hubId, state))
        {
            var obstacle = ObstacleIn(cell, id);
            if (obstacle == Obstacle.None) continue;
            worst = obstacle;
            if (obstacle == Obstacle.Block) break;
        }
        if (worst != Obstacle.None)
        {
            if (!serverMode) world.Toast.Show(worst == Obstacle.Block ? NoRoomText : InTheWayText);
            return false;
        }

        Put(hubCell.BlockCell(), hubId, state, skipHub: false);
        return true;
    }

    /// <summary>
    /// The cells a placement of the wheel <paramref name="hubId"/> into <paramref name="hubCell"/> would fill, each free or
    /// in the way, for the preview.
    /// </summary>
    internal IEnumerable<GhostSpot> Preview(Vector3 hubCell, ushort hubId, byte state)
    {
        foreach (var (cell, id, _) in CellsOf(hubCell.BlockCell(), hubId, state))
            yield return new GhostSpot(cell, id, ObstacleIn(cell, id) == Obstacle.None ? GhostCell.Missing : GhostCell.Wrong,
                GhostLook.Outline);
    }

    /// <summary>
    /// Takes down the whole wheel the cell <paramref name="cell"/> belongs to, whichever cell that is, for
    /// <paramref name="player"/>. It drops its one item there when <paramref name="dropsLoot"/>; a rim left alone by a hub
    /// already gone drops nothing. The caller runs the hooks round <paramref name="cell"/> itself, as after any break.
    /// </summary>
    internal void TakeDown(Vector3 cell, ushort id, byte state, bool dropsLoot, PlayerContext player)
    {
        var others = WheelCells.OthersOf(chunks, id, state, cell, out var hubStands);
        if (!Remove(cell)) return;
        others.RemoveAll(other => !Remove(other));
        if (dropsLoot && hubStands) drops.SpawnLoot(WheelShape.HubBlockOf(id), cell);
        // The cell may hold the wheel's water now, which RemoveBlock's own report (of an emptied cell) leaves out
        world.Edits.RaiseBlockEdited(cell);
        foreach (var other in others) RunRemovalHooks(other, player);
    }

    /// <summary>Every <see cref="PowerConfig.SweepSeconds"/>, makes every loaded wheel whole or takes it down (see the class
    /// summary). The authoritative side only.</summary>
    internal void Update(float deltaTime)
    {
        _sweepClock -= deltaTime;
        if (_sweepClock > 0f) return;
        _sweepClock = PowerConfig.SweepSeconds;

        // The edits below change the very chunks the sweep reads, so it is read out first
        List<((int X, int Y, int Z) Cell, ushort Id)> broken = [];
        foreach (var (cell, id) in PaletteSweep.CellsHolding(chunks, WheelIds))
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out var state) && !IsWhole(cell, id, state))
                broken.Add((cell, id));
        if (broken.Count == 0) return;

        using var batch = chunks.BatchRemesh();
        foreach (var (cell, id) in broken)
            // An earlier one of the list may have taken this cell down with it
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var now, out var state) && now == id && !IsWhole(cell, id, state))
                Mend(cell, id, state);
    }

    // Whether a wheel's cell stands as it should as far as is loaded: a hub with its whole rim, a rim cell with its hub
    private bool IsWhole((int X, int Y, int Z) cell, ushort id, byte state)
    {
        WheelShape.TryHubOf(id, state, cell, out var hub);
        if (hub != cell)
            return !chunks.TryGetCell(hub.X, hub.Y, hub.Z, out var there, out var thereState)
                   || (Content.Blocks.FloodedBlocks.DryOf(there) == WheelShape.HubBlockOf(id)
                       && WheelShape.AxisOf(there, thereState) == WheelShape.AxisOf(id, state));
        foreach (var (rim, own) in WheelShape.RimOf(hub, WheelShape.AxisOf(id, state)))
            if (chunks.ChunkAt(rim.X, rim.Y, rim.Z) != null && !WheelCells.IsRim(chunks, BlockType.ById[id]!, rim, own, out _))
                return false;
        return true;
    }

    private void Mend((int X, int Y, int Z) cell, ushort id, byte state)
    {
        var corner = new Vector3(cell.X, cell.Y, cell.Z);
        var isHub = BlockType.ById[id]!.WheelRimId != 0;
        if (isHub && WheelCells.OthersOf(chunks, id, state, corner, out _).Count == 0)
        {
            var hubId = WheelShape.HubBlockOf(id);
            var own = Content.Blocks.FloodedBlocks.OwnState(id, state);
            var worst = Obstacle.None;
            foreach (var (at, rimId, _) in CellsOf(cell, hubId, own))
            {
                if (at == cell) continue;
                // Wait for the chunks round it, and for a body to step out of its way
                if (chunks.ChunkAt(at.X, at.Y, at.Z) == null) return;
                var obstacle = ObstacleIn(at, rimId);
                if (worst != Obstacle.Block && obstacle != Obstacle.None) worst = obstacle;
            }
            if (worst == Obstacle.Body) return;
            if (worst == Obstacle.None)
            {
                Put(cell, hubId, own, skipHub: true);
                return;
            }
        }

        var player = world.LocalPlayer.LocalContext();
        TakeDown(corner, id, state, dropsLoot: true, player);
        RunRemovalHooks(corner, player);
    }

    // Every cell of a wheel with the dry block and own state that go into it, the hub first
    private static IEnumerable<((int X, int Y, int Z) Cell, ushort Id, byte Own)> CellsOf((int X, int Y, int Z) hub, ushort hubId,
        byte state)
    {
        yield return (hub, hubId, state);
        var rimId = BlockType.ById[hubId]!.WheelRimId;
        foreach (var (cell, own) in WheelShape.RimOf(hub, WheelShape.AxisOf(hubId, state)))
            yield return (cell, rimId, own);
    }

    private Obstacle ObstacleIn((int X, int Y, int Z) cell, ushort wheelId)
    {
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var existing, out var existingState)
            || !WheelCells.MayStandIn(wheelId, existing, existingState)
            || world.Railway.KeepsFree(cell.X, cell.Y, cell.Z))
            return Obstacle.Block;
        var corner = new Vector3(cell.X, cell.Y, cell.Z);
        if (world.Placer.RefusedByGarden(corner, wheelId, quiet: true)) return Obstacle.Block;
        return falling.OverlapsAny(cell.X, cell.Y, cell.Z) || world.Placer.BodyBlocksPlacement(corner)
            ? Obstacle.Body
            : Obstacle.None;
    }

    // Writes the wheel's cells, each holding on to its water, and runs the placement hooks for every one
    private void Put((int X, int Y, int Z) hub, ushort hubId, byte state, bool skipHub)
    {
        using var batch = chunks.BatchRemesh();
        foreach (var (cell, dryId, own) in CellsOf(hub, hubId, state))
        {
            if (skipHub && cell == hub) continue;
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) is not { } chunk) continue;
            chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var existing, out var existingState);
            var (id, held) = WheelCells.Standing(dryId, own, existing, existingState);
            var corner = new Vector3(cell.X, cell.Y, cell.Z);
            if (!chunk.PlaceBlockAt(corner, id, chunks, held)) continue;
            fluids.ScheduleAround(corner);
            leafDecay.ScheduleAround(corner);
            world.Edits.RaiseBlockEdited(corner);
        }
    }

    private bool Remove(Vector3 cell)
    {
        var (x, y, z) = cell.BlockCell();
        return chunks.ChunkAt(x, y, z)?.RemoveBlockAt(cell, chunks) == true;
    }

    // What a mined cell runs, for the cells that came down with it
    private void RunRemovalHooks(Vector3 cell, PlayerContext player)
    {
        fluids.ScheduleAround(cell);
        leafDecay.ScheduleAround(cell);
        world.Edits.PopUnsupportedAround(cell, player);
        if (!clientMode) falling.Disturb(chunks, fluids, (int)cell.X, (int)cell.Y, (int)cell.Z);
        world.Edits.RaiseBlockEdited(cell);
    }
}
