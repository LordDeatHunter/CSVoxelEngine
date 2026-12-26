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
/// and a crouched empty hand takes what waits back. On an orb table: held empty orbs or a partly filled orb go on, and any
/// other click opens its screen (<see cref="OrbTable"/>). Anywhere, a
/// crouched click with a partial orb in hand lets its gas out (<see cref="TryVent"/>). Singleplayer and a server's replay
/// of a client's Use intent change the world here; a client only claims the click. Main thread only.
/// </summary>
internal sealed class ArcanaWorksInteraction(World world, ChunkManager chunks)
{
    private ArcanaWorks Works => world.Works;

    /// <summary>A player at an orb table: orbs put on by hand and its screen.</summary>
    internal OrbTableInteraction OrbTable { get; } = new(world, chunks);

    /// <summary>Where the works' drops and sounds go.</summary>
    internal ArcanaWorksOutlet Outlet { get; } = new(world);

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
        world.Sounds.PlayAt(SfxLibrary.OrbVentGroup, player.Eye);
        return true;
    }

    /// <summary>Claims a right-click on an alembic, or on an orb table with an orb it takes in hand
    /// (<see cref="OrbTableInteraction.TryOpen"/> is asked first), and works it (see the class summary).</summary>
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
                if (!world.IsClientMode) OrbTable.TryPut(cell, player);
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

    // Puts count of an item into the inventory, dropping what does not fit
    private void Give(Inventory inventory, ushort id, int count, Vector3 at)
    {
        world.DropSpawner.SpawnAt(id, at, count: count - inventory.AddUpTo(id, count));
    }
}
