using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Loot;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Stumps;

/// <summary>
/// What a player's clicks do to a tree stump: right-click stands a held log on an empty stump or, on one holding a log,
/// lifts that log back into the inventory (a crouched click does that too, as at every station: <see cref="Interaction.Stations.StationTakeOut"/>);
/// a left-click blow wobbles the log. The mutations run on the authoritative world; a connected client only claims the
/// click (the server replays it) and waits for the station snapshot. Owned by <see cref="Interaction.RightClickAction"/>.
/// </summary>
internal sealed class StumpInteraction(World world, bool clientMode)
{
    /// <summary>
    /// The stump cell the player aims at within <paramref name="reach"/>, or false for any other target.
    /// </summary>
    internal bool TryTarget(PlayerContext player, float reach, out (int X, int Y, int Z) cell)
    {
        cell = default;
        var chunks = world.GetChunkManager();
        if (!player.Raycast(reach, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id]?.IsStump != true) return false;
        cell = (x, y, z);
        return true;
    }

    /// <summary>
    /// Right-click: places the held log on an empty stump, or picks the log off a loaded one. Returns whether the click
    /// belonged to the stump (a stump with nothing to place on it and nothing standing on it is not claimed).
    /// </summary>
    internal bool TryUse(PlayerContext player, float reach)
    {
        if (player.IsSneaking || !TryTarget(player, reach, out var cell)) return false;

        var stumps = world.Stations.Stumps;
        var inventory = player.Inventory;
        if (stumps.LogAt(cell.X, cell.Y, cell.Z) != null)
        {
            if (clientMode) return true;
            var logId = stumps.TryTake(cell.X, cell.Y, cell.Z);
            if (logId != 0 && !inventory.Add(logId))
                world.DropSpawner.Spawn(logId, new Vector3(cell.X, cell.Y, cell.Z));
            return true;
        }

        var held = inventory.SelectedBlockId;
        if (held == 0 || inventory.SelectedCount <= 0 || !StumpManager.IsLog(held)) return false;
        if (clientMode) return true;
        if (!stumps.TryPlace(world.GetChunkManager(), cell.X, cell.Y, cell.Z, held, player.Eye, player.Forward)) return false;
        if (!player.IsCreative)
            inventory.ConsumeSelected();
        return true;
    }

    /// <summary>
    /// A left-click blow on the stump cell: an axe's (<paramref name="split"/>) is one of the <see cref="BlockType.SplitHits"/>
    /// that split the log standing on it into its <see cref="BlockType.SplitLoot"/>, thrown out into the item pipes against
    /// the stump first (<see cref="Simulation.WorkStations.WorldStations.StationOutput"/>) and over the stump as drops (the
    /// earlier blows only open it and wobble it); anything else wobbles it. Returns whether the
    /// stump holds a log, so the caller knows the blow was not a mining hit (the stump itself can only be mined bare).
    /// A log of a wood with no split table only ever wobbles.
    /// </summary>
    internal bool TryHit(Vector3 cell, bool split) => TryHit((int)cell.X, (int)cell.Y, (int)cell.Z, split);

    /// <inheritdoc cref="TryHit(Vector3, bool)"/>
    internal bool TryHit(int x, int y, int z, bool split)
    {
        if (world.Stations.Stumps.LogAt(x, y, z) is not { } log) return false;
        if (clientMode) return true;

        var block = BlockType.ById[log.LogId];
        if (split && block?.SplitLoot is { } table)
        {
            // Each blow opens the log a little more; the last one splits it
            log.SplitHits++;
            if (log.SplitHits >= block.SplitHits)
                Split(x, y, z, log, table);
            else
                world.Stations.Stumps.Wobble(x, y, z);
        }
        else
        {
            world.Stations.Stumps.Wobble(x, y, z);
        }
        return true;
    }

    private void Split(int x, int y, int z, StumpLog log, LootTable table)
    {
        world.Stations.Stumps.TryTake(x, y, z);
        var rolled = new List<ushort>();
        table.Roll(new LootContext(x, y, z), rolled);

        var top = new Vector3(x + 0.5f + log.OffsetX, y + StumpConfig.StumpTop + StumpConfig.LogHeight / 2f, z + 0.5f + log.OffsetZ);
        foreach (var (id, count) in DropManager.Piles(rolled))
            world.Stations.StationOutput.ThrowOut((x, y, z), id, count, (left, n) =>
            {
                var scatter = new Vector3(Random.Shared.NextSingle() - 0.5f, 0f, Random.Shared.NextSingle() - 0.5f) * StumpConfig.SplitScatter;
                world.DropSpawner.SpawnAt(left, top, scatter + new Vector3(0f, StumpConfig.SplitLift, 0f), count: n);
            });
    }
}
