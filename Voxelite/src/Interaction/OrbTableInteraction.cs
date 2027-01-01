using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// A player at an orb table (<see cref="OrbTableManager"/>): a right-click with an orb it takes puts the orb on
/// (<see cref="TryPut"/>), any other opens its screen (<see cref="TryOpen"/>), and every press on that screen is one
/// <see cref="OrbTableMove"/>, judged here (the table still there and in reach) on the authoritative side: singleplayer, or
/// a server for a client's intent. What the inventory has no room for drops on the table. Owned by
/// <see cref="ArcanaWorksInteraction"/>; main thread only.
/// </summary>
internal sealed class OrbTableInteraction(World world, ChunkManager chunks)
{
    // How far past the click's own reach a press on the open screen still counts, as on the other station screens
    private const float ScreenSlack = 1f;

    private OrbTableManager Tables => world.Stations.Works.OrbTables;

    /// <summary>Whether the table at <paramref name="cell"/> stands and an eye there reaches it: what keeps its screen
    /// open.</summary>
    internal bool InReach(Vector3 eye, (int X, int Y, int Z) cell) =>
        OrbTableManager.IsTable(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z))
        && Vector3.Distance(eye, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f)) <= World.InteractionReach + ScreenSlack;

    /// <summary>Claims a right-click on an orb table with nothing in hand that it takes: the local player opens its screen on
    /// <paramref name="cell"/>, and nothing changes here. A crouched click with a partial orb is left to
    /// <see cref="ArcanaWorksInteraction.TryVent"/>.</summary>
    internal bool TryOpen(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        if (!player.Raycast(maxDistance, chunks, out cell, out _)) return false;
        var at = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        if (!OrbTableManager.IsTable(chunks.GetBlockGlobal(at.Item1, at.Item2, at.Item3))) return false;
        var held = player.Inventory.HeldItem;
        if (player.IsSneaking && held != null && OrbFillFrames.PartialTierOf(held.Id) > 0) return false;
        return held == null || !Takes(at, held.Id);
    }

    // Whether the table takes an orb of that id now (an empty one, or a partly filled one onto a free cradle)
    private bool Takes((int X, int Y, int Z) cell, ushort id)
    {
        var block = chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z);
        return Tables.TakesEmpty(cell, block, id) || Tables.TakesPartial(cell, block, OrbFillFrames.PartialTierOf(id));
    }

    /// <summary>A right-click with an orb the table takes: as much of the held stack as fits, or the held partial orb.</summary>
    internal void TryPut((int X, int Y, int Z) cell, PlayerContext player)
    {
        if (player.Inventory.HeldItem is not { } held) return;
        if (OrbTableManager.EmptyTierOf(held.Id) > 0) PutEmpties(cell, player, held.Id, player.Inventory.SelectedCount);
        else PutPartial(cell, player, player.Inventory.SelectedToolInstance);
    }

    /// <summary>Judges and applies one press on the screen of the table at <paramref name="cell"/> for
    /// <paramref name="player"/>; false, changing nothing, for a table out of reach or gone and a move it refuses.</summary>
    internal bool Apply((int X, int Y, int Z) cell, PlayerContext player, OrbTableMove move)
    {
        if (!InReach(player.Eye, cell)) return false;
        switch (move.Action)
        {
            case OrbTableAction.Pick:
                var all = ArcanaRegistry.Catalog.All;
                if (move.Value < 0 || move.Value > all.Count) return false;
                Tables.Pick(cell, chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z), move.Value == 0 ? null : all[move.Value - 1]);
                return true;
            case OrbTableAction.Infuse:
                var running = Tables.StateAt(cell) is { Infusing: true };
                if (!world.Stations.Works.TryInfuse(chunks, cell, true)) return false;
                if (!running) world.Sounds.PlayAt(SfxLibrary.OrbInfuseGroup, TopOf(cell));
                return true;
            case OrbTableAction.Stop:
                return world.Stations.Works.TryInfuse(chunks, cell, false);
            case OrbTableAction.PutEmpties:
                return PutEmpties(cell, player, move.Id, move.Value);
            case OrbTableAction.PutPartial:
                return PutPartial(cell, player, move.Value);
            case OrbTableAction.TakeEmpties:
            {
                var taken = Tables.TakeEmpties(cell, move.Value, out var id);
                return Give(cell, player.Inventory, id, taken);
            }
            case OrbTableAction.TakePartial:
                if (Tables.TakePartial(cell) is not { } partial) return false;
                if (!player.Inventory.AddInstance(partial)) world.DropSpawner.SpawnInstance(partial, TopOf(cell));
                return true;
            case OrbTableAction.TakeFilled:
                return Give(cell, player.Inventory, move.Id, Tables.TakeFilled(cell, move.Id, move.Value));
            default:
                return false;
        }
    }

    private static Vector3 TopOf((int X, int Y, int Z) cell) => new(cell.X + 0.5f, cell.Y + 1f, cell.Z + 0.5f);

    // Up to count (0 for all) of the empty orbs the player carries; creative ones are not used up
    private bool PutEmpties((int X, int Y, int Z) cell, PlayerContext player, ushort id, int count)
    {
        var carried = player.Inventory.CountFor(id);
        var taken = Tables.TryLoad(cell, chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z), id,
            count <= 0 ? carried : Math.Min(count, carried));
        if (taken <= 0) return false;
        if (!player.IsCreative) player.Inventory.Remove(id, taken);
        PlayInsert(cell, id);
        return true;
    }

    private bool PutPartial((int X, int Y, int Z) cell, PlayerContext player, int instanceId)
    {
        if (player.Inventory.GetToolStack(instanceId) is not { } stack || !Tables.TryLoadPartial(cell,
                chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z), OrbFillFrames.PartialTierOf(stack.DefinitionId),
                stack.Has<OrbFillComponent>() ? stack.Get<OrbFillComponent>() : default))
            return false;
        player.Inventory.RemoveTool(instanceId);
        PlayInsert(cell, stack.DefinitionId);
        return true;
    }

    private void PlayInsert((int X, int Y, int Z) cell, ushort id)
    {
        if (Items.ItemRegistry.TryGet(id) is { } item) world.Sounds.PlayAt(item.InsertSfx, TopOf(cell));
    }

    // Puts what was taken off into the inventory, dropping what does not fit; false when nothing was
    private bool Give((int X, int Y, int Z) cell, Inventory inventory, ushort id, int count)
    {
        if (count <= 0) return false;
        world.DropSpawner.SpawnAt(id, TopOf(cell), count: count - inventory.AddUpTo(id, count));
        return true;
    }
}
