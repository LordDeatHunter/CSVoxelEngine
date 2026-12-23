using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Stations;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The right-clicks of the arcana works (<see cref="ArcanaWorks"/>), owned by <see cref="BlockInteractions"/>. On an
/// alembic (either half): a held thing that smelts goes in (as much of the stack as fits), an empty hand stirs the glass
/// and a crouched empty hand takes what waits back. On an orb table: held empty orbs or a partly filled orb go on, an
/// empty hand takes the filled orbs, else the orb being filled (a partial orb carrying its gas), else the empties, and a
/// crouched empty hand sets the table to the next aspect it is offered (<see cref="ArcanaWorks.OfferedAt"/>). Anywhere, a
/// crouched click with a partial orb in hand lets its gas out (<see cref="TryVent"/>). Singleplayer and a server's replay
/// of a client's Use intent change the world here; a client only claims the click. Main thread only.
/// </summary>
internal sealed class ArcanaWorksInteraction(World world, ChunkManager chunks)
{
    private ArcanaWorks Works => world.Works;

    /// <summary>A crouched click holding a partial orb: its gas escapes and it becomes the empty orb of its tier.</summary>
    internal bool TryVent(PlayerContext player)
    {
        var inventory = player.Inventory;
        if (!player.IsSneaking || inventory.HeldItem is not { } held || OrbFillFrames.PartialTierOf(held.Id) is not (var tier and > 0))
            return false;
        if (world.IsClientMode) return true;
        if (InventoryOrbLedger.IdOf(OrbItem.Empty(tier)) is not { } empty) return true;
        if (!inventory.RemoveTool(inventory.SelectedToolInstance)) return true;
        if (!inventory.Add(empty)) world.DropSpawner.SpawnAt(empty, player.Eye);
        world.Sounds.PlayAt(SfxLibrary.PoofGroup, player.Eye);
        return true;
    }

    /// <summary>Claims a right-click on an alembic or an orb table and works it (see the class summary).</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var cell = ((int)hit.X, (int)hit.Y, (int)hit.Z);
        switch (ArcanaWorkProfile.Of(chunks.GetBlockGlobal(cell.Item1, cell.Item2, cell.Item3))?.Kind)
        {
            case ArcanaWorkKind.Alembic:
                if (!world.IsClientMode) UseAlembic(AlembicManager.LowerCellOf(chunks, cell)!.Value, player);
                return true;
            case ArcanaWorkKind.OrbTable:
                if (!world.IsClientMode) UseTable(cell, player);
                return true;
            default:
                return false;
        }
    }

    private void UseAlembic((int X, int Y, int Z) lower, PlayerContext player)
    {
        var inventory = player.Inventory;
        var block = chunks.GetBlockGlobal(lower.X, lower.Y, lower.Z);
        var at = new Vector3(lower.X + 0.5f, lower.Y + 1.5f, lower.Z + 0.5f);
        var held = inventory.HeldItem;
        if (held != null && AlembicManager.Smelts(held.Id))
        {
            var taken = Works.Alembics.TryInsert(lower, block, held.Id, inventory.SelectedCount);
            if (taken > 0) world.Sounds.PlayAt(held.InsertSfx, at, player.PlayerId);
            if (!player.IsCreative)
                for (var i = 0; i < taken; i++) inventory.ConsumeSelected();
            return;
        }
        if (held != null) return;
        if (player.IsSneaking)
        {
            if (Works.Alembics.TryTake(lower, out var id, out var count)) Give(inventory, id, count, at);
            return;
        }
        Works.Alembics.Stir(lower, block, ArcanaRegistry.Catalog);
        world.Sounds.PlayAt(SfxLibrary.SwooshGroup, at);
    }

    private void UseTable((int X, int Y, int Z) cell, PlayerContext player)
    {
        var inventory = player.Inventory;
        var block = chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z);
        var at = new Vector3(cell.X + 0.5f, cell.Y + 1f, cell.Z + 0.5f);
        var tables = Works.OrbTables;
        if (inventory.HeldItem is { } held)
        {
            if (OrbTableManager.EmptyTierOf(held.Id) > 0)
            {
                var taken = tables.TryLoad(cell, block, held.Id, inventory.SelectedCount);
                if (taken > 0) world.Sounds.PlayAt(held.InsertSfx, at, player.PlayerId);
                if (!player.IsCreative)
                    for (var i = 0; i < taken; i++) inventory.ConsumeSelected();
            }
            else if (OrbFillFrames.PartialTierOf(held.Id) is var tier and > 0
                     && inventory.GetToolStack(inventory.SelectedToolInstance) is { } stack
                     && tables.TryLoadPartial(cell, block, tier, stack.Has<OrbFillComponent>() ? stack.Get<OrbFillComponent>() : default))
            {
                inventory.RemoveTool(stack.InstanceId);
                world.Sounds.PlayAt(held.InsertSfx, at, player.PlayerId);
            }
            return;
        }
        if (player.IsSneaking)
        {
            if (tables.CycleAspect(cell, block, Works.OfferedAt(chunks, cell)) != null)
                world.Sounds.PlayAt(SfxLibrary.UiClickGroup, at);
            return;
        }
        var filled = new List<ushort>();
        if (tables.TakeFilled(cell, filled))
        {
            foreach (var id in filled) Give(inventory, id, 1, at);
            return;
        }
        if (!tables.TakeFilling(cell, out var partial, out var emptyId, out var emptyCount)) return;
        if (partial != null && !inventory.AddInstance(partial)) world.DropSpawner.SpawnInstance(partial, at);
        Give(inventory, emptyId, emptyCount, at);
    }

    /// <summary>1 or 2 for a partial orb item, 0 for anything else.</summary>
    // Puts count of an item into the inventory, dropping what does not fit
    private void Give(Inventory inventory, ushort id, int count, Vector3 at)
    {
        for (var i = 0; i < count; i++)
            if (!inventory.Add(id))
                world.DropSpawner.SpawnAt(id, at);
    }
}
