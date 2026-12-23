using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation.Maps;

/// <summary>
/// The map items' reads on the authoritative side (singleplayer or a server; a client only predicts them): a read
/// snapshots what the player has marked and searches for the nearest unmarked place of its kind in the background
/// (<see cref="StructureSearches"/>, since a cold volcano search costs tens of milliseconds); once found it marks it and
/// spends one map, unless creative, and a read that finds nothing spends nothing. Each step is toasted to the player who
/// read it: the local toast, or the toast queue a server sends to that player's client
/// (<see cref="ServerPlayer.Toasts"/>). One read at a time per player. A tower whose king falls leaves every map it was
/// marked on. Main thread only.
/// </summary>
internal sealed class MapReadings
{
    private readonly World _world;
    private readonly HashSet<Inventory> _reading = new(ReferenceEqualityComparer.Instance);

    internal MapReadings(World world)
    {
        _world = world;
        // A conquered tower is no longer a tower to find: it leaves the map of everyone who marked it
        world.Towers.BossDefeated += ForgetConqueredTower;
    }

    /// <summary>Whether <paramref name="inventory"/>'s player has a read still searching.</summary>
    internal bool IsReading(Inventory inventory) => _reading.Contains(inventory);

    /// <summary>
    /// Starts <paramref name="reader"/>'s read of a map of item <paramref name="mapItem"/> marking
    /// <paramref name="place"/>; false, starting nothing, while one of theirs is still searching.
    /// </summary>
    internal bool Start(PlayerContext reader, MapPlace place, ushort mapItem)
    {
        var inventory = reader.Inventory;
        if (!_reading.Add(inventory)) return false;
        var skip = PlaceMarking.SkipFor(place, inventory.MarksOf(place), _world.Towers);
        var x = reader.Eye.X;
        var z = reader.Eye.Z;
        var source = _world.GetChunkManager().WorldSource;
        _world.Searches.Run(
            () => PlaceMarking.TryFindNearest(place, x, z, skip, source, out var found) ? found : (StructureLocation?)null,
            found => Finish(reader, place, mapItem, found));
        Notify(inventory, MapPlaces.Reading);
        return true;
    }

    private void Finish(PlayerContext reader, MapPlace place, ushort mapItem, StructureLocation? found)
    {
        var inventory = reader.Inventory;
        _reading.Remove(inventory);
        // A server player who left while their map was read keeps it: their save already went out
        if (!IsOnline(inventory)) return;
        if (found is not { } at)
        {
            Notify(inventory, MapPlaces.RefusalText(place));
            return;
        }
        var marks = inventory.MarksOf(place);
        // A group member marked it meanwhile: it is on the map already, and this map is kept
        if (!marks.Contains(at.X, at.Z))
        {
            // A map dropped or used up while it was read marks nothing
            if (!reader.IsCreative && inventory.Remove(mapItem, 1) == 0) return;
            marks.Add(at.X, at.Z);
            FlagInventoryChanged(inventory);
        }
        Notify(inventory, MapPlaces.MarkedText(place, at.Distance));
    }

    // Every player who marked the tower whose king just fell forgets it: the local player, and each connected one
    private void ForgetConqueredTower(TowerRecord record)
    {
        _world.Inventory.TowerMarks.Remove(record.CenterX, record.CenterZ);
        foreach (var serverPlayer in _world.ServerPlayers)
            if (serverPlayer.Inventory.TowerMarks.Remove(record.CenterX, record.CenterZ))
                serverPlayer.InventoryChanged = true;
    }

    private bool IsOnline(Inventory inventory) =>
        ReferenceEquals(inventory, _world.Inventory) || ServerPlayerOf(inventory) != null;

    private ServerPlayer? ServerPlayerOf(Inventory inventory) =>
        _world.ServerPlayers.FirstOrDefault(p => ReferenceEquals(p.Inventory, inventory));

    // The server resends the inventory of the player a read changed outside its stacks
    private void FlagInventoryChanged(Inventory inventory)
    {
        if (ServerPlayerOf(inventory) is { } player) player.InventoryChanged = true;
    }

    private void Notify(Inventory inventory, string text)
    {
        if (ServerPlayerOf(inventory) is { } player) player.Toasts.Enqueue(text);
        else _world.Toast.Show(text);
    }
}
