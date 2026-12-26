using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// Brings the Lost Gardens of a save up to the present deal of rooms, gates and keys. A layout is never saved, so when its
/// deal changes the numbers in a save name other rooms and gates, and the saved chunks still hold the old ones among new
/// neighbors: a key might be missing or a gate have nothing left that opens it. So a floor of an unconquered garden where
/// anything was done, or with a saved chunk on its rooms, counts as finished: its gates open, the way down included. Any other
/// floor is as new. Pure: it rewrites the data before <see cref="GardenManager.Restore"/> reads it.
/// </summary>
internal static class GardenDealUpgrade
{
    /// <summary>The deal's version, saved with the stations (<see cref="StationSaveData.GardenDeal"/>). Raise it whenever a
    /// garden already in a world gets other rooms, gates or keys.</summary>
    internal const int Version = 1;

    /// <summary>Upgrades <paramref name="saved"/> if an older deal wrote it, with the keys of the world's saved
    /// chunks (<see cref="ChunkKey"/>).</summary>
    internal static void Apply(StationSaveData saved, IEnumerable<long> savedChunks)
    {
        if (saved.GardenDeal >= Version) return;
        saved.GardenDeal = Version;
        var floors = TouchedFloors(savedChunks);
        foreach (var data in saved.Gardens ?? [])
        {
            if (data is not { Unconquered: true, Cell: [var cellX, var cellZ, var set] }) continue;
            // One naming no garden is left for the restore to skip
            if (!GardenManager.IsSet(set) || !GardenPlacement.TryGetSite(cellX, cellZ, set, out var site)) continue;
            floors.Remove(site.Key, out var touched);
            Finish(data, site, touched.Floors ?? []);
        }
        var conquered = (saved.Gardens ?? []).Where(d => d is { Unconquered: false, Cell.Length: 3 })
            .Select(d => (d.Cell![0], d.Cell[1], d.Cell[2])).ToHashSet();
        foreach (var (key, (site, touched)) in floors)
        {
            if (conquered.Contains(key)) continue;
            var data = new StationSaveData.GardenData { Cell = [site.CellX, site.CellZ, site.Set], Unconquered = true };
            Finish(data, site, touched);
            (saved.Gardens ??= []).Add(data);
        }
    }

    private static Dictionary<(int, int, int), (GardenSite Site, HashSet<int> Floors)> TouchedFloors(IEnumerable<long> savedChunks)
    {
        var floors = new Dictionary<(int, int, int), (GardenSite Site, HashSet<int> Floors)>();
        foreach (var chunk in savedChunks)
        {
            ChunkKey.Unpack(chunk, out var cx, out var cy, out var cz);
            int x = cx * Chunk.Size, y = cy * Chunk.Size, z = cz * Chunk.Size;
            foreach (var site in GardenPlacement.SitesInChunk(x, y, z))
            {
                var touched = GardenCells.RoomFloorsIn(site, x, y, z);
                if (touched.Count == 0) continue;
                if (!floors.TryAdd(site.Key, (site, touched))) floors[site.Key].Floors.UnionWith(touched);
            }
        }
        return floors;
    }

    // Who was beaten is forgotten: another garrison waits in the rooms that are left
    private static void Finish(StationSaveData.GardenData data, GardenSite site, HashSet<int> touched)
    {
        var old = new GardenProgress(site.Layout);
        old.Restore(data.Rooms, data.Keys, data.Gates);
        var now = new GardenProgress(site.Layout);
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
            if (touched.Contains(floor) || old.IsStartedOn(floor)) now.FinishFloor(floor);
        (data.Rooms, data.Keys, data.Gates) = now.Capture();
        data.Beaten = null;
    }
}
