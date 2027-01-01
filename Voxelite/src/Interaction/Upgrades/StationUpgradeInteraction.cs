using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// A crafting station's upgrades (<see cref="StationUpgrade"/>: a saw or a wirecutter on a workbench, the King's Jaw): set
/// with a right-click on either half, worn by the crafts that name them and taken back from the station's window. An item
/// an upgrade takes goes on, spending it from the hand (creative spends nothing) and keeping its wear
/// (<see cref="StationToolManager"/>); a second one is refused, spends nothing and says so. Any other crouched click opens
/// the window (<see cref="TryOpen"/>), whose clicks are <see cref="TryTake"/>. A change is a state write to both halves
/// through the edit hooks (saved, journaled to every client, remeshed at once); breaking the station drops what it carries
/// with its loot (<see cref="TakeLoot"/>). Owned by <see cref="BlockInteractions"/>; setting is predicted by a client,
/// taking and breaking are the authoritative side's alone.
/// </summary>
internal sealed class StationUpgradeInteraction(World world, ChunkManager chunks, Action<Vector3, byte> writeCellState)
{
    // How far past the click's own reach a click in the open window still counts, as on the other station screens
    private const float WindowSlack = 1f;

    private StationToolManager Tools => world.Stations.StationTools;

    /// <summary>Claims a right-click on a station with an item one of its upgrades takes, which sets it or is refused (see
    /// the class summary). False for any other click.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (inventory.HeldItem is not { } held || !player.Raycast(maxDistance, chunks, out var hit, out _)
            || !TryStationAt(hit.BlockCell(), out var cell, out var station, out var state)
            || StationUpgrades.For(station.Upgrades, held.Id) is not { } upgrade)
            return false;
        if (upgrade.IsSet(state))
        {
            // Only the player's own screen hears of it: a server replaying the click has no one to tell
            if (player.Camera != null)
                world.Hud.Toast.Show($"This {station.DisplayName} already has {upgrade.Label}");
            return true;
        }
        Tools.Put(cell, upgrade, inventory.GetToolStack(inventory.SelectedToolInstance) ?? new ItemStack(0, held));
        Write(cell, station.Id, state, StationUpgrades.With(state, upgrade));
        Sound(held, cell, player);
        if (!player.IsCreative)
            BlockInteractions.SpendStationInput(inventory);
        return true;
    }

    /// <summary>Claims a crouched right-click on either half of a station that takes upgrades: the local player opens its
    /// window on <paramref name="cell"/>, and nothing changes here. Asked after every other use of the click, so an item
    /// that goes on the station, or a crouched block, never gets here.</summary>
    internal bool TryOpen(float maxDistance, PlayerContext player, out (int X, int Y, int Z) cell)
    {
        cell = default;
        if (!player.IsSneaking || !player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        cell = hit.BlockCell();
        return TryStationAt(cell, out _, out _, out _);
    }

    /// <summary>The station whose half at <paramref name="cell"/> an eye there reaches, with its main cell: what keeps its
    /// window open.</summary>
    internal bool TryReach(Vector3 eye, (int X, int Y, int Z) cell, out (int X, int Y, int Z) main, out BlockType station,
        out byte state) =>
        TryStationAt(cell, out main, out station, out state)
        && Vector3.Distance(eye, CenterOf(cell)) <= World.InteractionReach + WindowSlack;

    /// <summary>Whether <paramref name="inventory"/> has room for <paramref name="tool"/>.</summary>
    internal static bool Fits(Inventory inventory, ItemStack tool) => inventory.CanAccept(tool.DefinitionId);

    /// <summary>A click in the window of the station at <paramref name="cell"/>: takes the tool of upgrade
    /// <paramref name="index"/> off into the player's inventory, wear and all. False, changing nothing, for a station out
    /// of reach or gone, an upgrade it does not carry (another player was first) and a full inventory.</summary>
    internal bool TryTake((int X, int Y, int Z) cell, int index, PlayerContext player)
    {
        if (!TryReach(player.Eye, cell, out var main, out var station, out var state)
            || (uint)index >= (uint)station.Upgrades.Length || !station.Upgrades[index].IsSet(state))
            return false;
        var upgrade = station.Upgrades[index];
        var tool = Tools.ToolAt(main, upgrade);
        if (!Fits(player.Inventory, tool)
            || !(Inventory.IsInstanceKind(tool.DefinitionId)
                ? player.Inventory.AddInstance(tool)
                : player.Inventory.Add(tool.DefinitionId, autoEquip: false)))
            return false;
        Tools.Take(main, upgrade);
        Write(main, station.Id, state, StationUpgrades.Without(state, upgrade));
        // Nobody predicted it, so the player who took it hears it from here too
        Sound(tool.Item, main, null);
        return true;
    }

    /// <summary>The tool a station broken at <paramref name="brokenCell"/> (either half, already cleared) had for an
    /// upgrade its <paramref name="state"/> says it carried, taken out of the registry; null when none was recorded.</summary>
    internal ItemStack? TakeLoot(ushort stationId, Vector3 brokenCell, byte state, StationUpgrade upgrade)
    {
        var cell = brokenCell.BlockCell();
        if (!Tools.Holds(cell, upgrade) && BlockType.ById[stationId] is { SideHalfId: not 0 } station)
            cell = (brokenCell - TallBlock.SideOffset(state & 3, station.SideHalfBehind)).BlockCell();
        return Tools.Holds(cell, upgrade) ? Tools.Take(cell, upgrade) : null;
    }

    /// <summary>Rescans the stations round <paramref name="eye"/> for <paramref name="crafter"/>: which are near
    /// (<see cref="CraftingStations.Refresh"/>), and the tools its crafts would wear.</summary>
    internal void RefreshNear(Inventory crafter, Vector3 eye)
    {
        crafter.NearTools.Begin((tool, crafts) =>
        {
            Wear(tool, crafts);
            RefreshNear(crafter, eye);
        });
        CraftingStations.Refresh(crafter.NearStations, chunks, eye, (cell, key, upgrade) =>
        {
            if (!TryStationAt(cell, out var main, out _, out _)) return false;
            var tool = Tools.ToolAt(main, upgrade);
            var uses = tool.UsesDurability ? tool.Get<DurabilityComponent>().UsesLeft : int.MaxValue;
            // A client's worn-out tool waits for the server to take it off
            if (uses <= 0) return false;
            crafter.NearTools.Offer(key, new NearStationTool(main, upgrade, uses));
            return true;
        });
    }

    // Wears a station's tool by some crafts; one that broke leaves the station with the sound every tool breaks with. A
    // client only wears its mirror and leaves the cell and the sound to the server
    private void Wear(NearStationTool tool, int crafts)
    {
        if (!TryStationAt(tool.Cell, out var main, out var station, out var state) || !tool.Upgrade.IsSet(state)
            || !Tools.Wear(main, tool.Upgrade, crafts) || world.IsClientMode) return;
        Tools.Take(main, tool.Upgrade);
        Write(main, station.Id, state, StationUpgrades.Without(state, tool.Upgrade));
        world.Sounds.PlayAt(SfxLibrary.ToolBreakGroup, CenterOf(main));
    }

    // The station with upgrades a cell is a half of, with its main cell, which its tools are kept by; false for any other
    // block and for a side half left without its main
    private bool TryStationAt((int X, int Y, int Z) cell, out (int X, int Y, int Z) main, out BlockType station, out byte state)
    {
        main = cell;
        station = null!;
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out state)) return false;
        var mainId = TallBlock.LowerOf(id);
        if (BlockType.ById[mainId] is not { Upgrades.Length: > 0 } type) return false;
        station = type;
        if (mainId == id) return true;
        if (!TallBlock.TryGetPartner(id, state, new Vector3(cell.X, cell.Y, cell.Z), out var partner, out _)) return false;
        main = partner.BlockCell();
        return chunks.TryGetCell(main.X, main.Y, main.Z, out var there, out _) && there == mainId;
    }

    // Both halves of a two-cell station share one state byte, so the new one goes to the other half too
    private void Write((int X, int Y, int Z) main, ushort id, byte state, byte target)
    {
        var cell = new Vector3(main.X, main.Y, main.Z);
        writeCellState(cell, target);
        if (TallBlock.TryGetPartner(id, state, cell, out var partner, out var partnerId)
            && chunks.TryGetCell((int)partner.X, (int)partner.Y, (int)partner.Z, out var there, out _)
            && there == partnerId)
            writeCellState(partner, target);
    }

    // The upgrade's item sounds going on or coming off like an item put into a station, for everyone near but the
    // player whose own client already played it
    private void Sound(Item item, (int X, int Y, int Z) cell, PlayerContext? player) =>
        world.Sounds.PlayAt(item.InsertSfx, CenterOf(cell), player?.PlayerId ?? 0);

    private static Vector3 CenterOf((int X, int Y, int Z) cell) => new(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
}
