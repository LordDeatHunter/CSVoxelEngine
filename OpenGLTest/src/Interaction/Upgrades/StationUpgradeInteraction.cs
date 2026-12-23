using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// Setting and taking back a crafting station's upgrades (<see cref="StationUpgrade"/>: a saw on a workbench, the King's
/// Jaw) with a right-click on either half. An item an upgrade takes puts it on, spending one from the hand (creative
/// spends nothing); one already there is refused, spends nothing and says so. A crouched empty hand takes back the
/// upgrade listed last of those it carries, the way a crouched empty hand takes the stack off a bare-handed work station.
/// Anything else is left to the rest of the right-click chain, so a plain click on a bench does what it always did.
/// The change is a state write to both halves through the edit hooks (saved, journaled to every client, remeshed at
/// once); breaking the station drops what it carries with its loot (<c>DropManager.SpawnLoot</c>). Owned by
/// <see cref="BlockInteractions"/>; singleplayer, a client's prediction and the server's replay run it alike.
/// </summary>
internal sealed class StationUpgradeInteraction(
    World world, ChunkManager chunks, Action<Vector3, byte> writeCellState, Action<Inventory, ushort, Vector3> give)
{
    /// <summary>Claims a right-click on a station that sets, refuses or takes back one of its upgrades (see the class
    /// summary). False when the click is none of those.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return false;
        var mainId = TallBlock.LowerOf(id);
        if (BlockType.ById[mainId] is not { Upgrades.Length: > 0 } station) return false;
        var cell = new Vector3(x, y, z);
        var inventory = player.Inventory;
        var held = inventory.HeldItem;

        if (held == null)
        {
            if (!player.IsSneaking || StationUpgrades.LastSet(station.Upgrades, state) is not { } last) return false;
            Write(cell, id, state, StationUpgrades.Without(state, last));
            Sound(last.ItemId, cell, player);
            give(inventory, last.ItemId, cell);
            return true;
        }

        if (StationUpgrades.For(station.Upgrades, held.Id) is not { } upgrade) return false;
        if (upgrade.IsSet(state))
        {
            // Only the player's own screen hears of it: a server replaying the click has no one to tell
            if (player.Camera != null)
                world.Toast.Show($"This {station.DisplayName} already has {upgrade.Label}");
            return true;
        }
        Write(cell, id, state, StationUpgrades.With(state, upgrade));
        Sound(held.Id, cell, player);
        if (!player.IsCreative)
            BlockInteractions.SpendStationInput(inventory);
        return true;
    }

    // Both halves of a two-cell station share one state byte, so the new one goes to the other half too
    private void Write(Vector3 cell, ushort id, byte state, byte target)
    {
        writeCellState(cell, target);
        if (TallBlock.TryGetPartner(id, state, cell, out var partner, out var partnerId)
            && chunks.TryGetCell((int)partner.X, (int)partner.Y, (int)partner.Z, out var there, out _)
            && there == partnerId)
            writeCellState(partner, target);
    }

    // The upgrade's item sounds going on or coming off like an item put into a station, for everyone near but the
    // player whose own client already played it
    private void Sound(ushort itemId, Vector3 cell, PlayerContext player)
    {
        if (Items.ItemRegistry.TryGet(itemId) is { } item)
            world.Sounds.PlayAt(item.InsertSfx, cell + new Vector3(0.5f), player.PlayerId);
    }
}
