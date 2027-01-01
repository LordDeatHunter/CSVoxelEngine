using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Ents;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Dungeons;

namespace VoxelEngine.Simulation.Dungeons;

/// <summary>
/// Keeps the first verdict on a dungeon, garden or ent site off the main thread. Asking for the sites near a player is
/// free once worldgen's caches hold them, but a cold one reads the ground of a whole site: 30 to 85 ms, a hitch in play.
/// <see cref="Ready"/> asks for everything around a player in the background and says when the scans that lay sleepers,
/// raise ents, track gardens and mark dungeons may look there; they run on a beat of seconds, so a moment's wait shows nowhere. Main
/// thread only; <paramref name="warm"/> is what runs in the background (every site kind's by default).
/// </summary>
internal sealed class SiteWarmup(StructureSearches searches, Action<int, int, int>? warm = null)
{
    // The square of columns one request answers for
    private const int AreaBlocks = 128;
    // Areas remembered before the memo starts over: few, since worldgen's caches forget old sites too
    private const int MemoCapacity = 64;

    private readonly Action<int, int, int> _warm = warm ?? WarmSites;
    // Per area whether its sites are in; one asked for and not in yet is false
    private readonly Dictionary<(int X, int Z), bool> _areas = [];

    /// <summary>Whether the sites a scan around <paramref name="eye"/> asks for are known; if not, they are asked for.</summary>
    internal bool Ready(Vector3 eye)
    {
        var area = (X: MathUtils.FloorDiv(MathUtils.FloorToInt(eye.X), AreaBlocks), Z: MathUtils.FloorDiv(MathUtils.FloorToInt(eye.Z), AreaBlocks));
        if (_areas.TryGetValue(area, out var known)) return known;
        if (_areas.Count >= MemoCapacity) _areas.Clear();
        _areas[area] = false;
        searches.Run(() =>
        {
            _warm(area.X * AreaBlocks + AreaBlocks / 2, area.Z * AreaBlocks + AreaBlocks / 2, AreaBlocks / 2 + ScanReach);
            return true;
        }, _ => _areas[area] = true, () => _areas.Remove(area));
        return false;
    }

    // The farthest any of the scans looks from its player
    private static readonly int ScanReach = (int)MathF.Ceiling(MathF.Max(
        MathF.Max(MobConfig.SleeperSpawnRadiusBlocks, ForestEntConfig.RaiseBlocks),
        MathF.Max(WorldFeatureConfig.DungeonDiscoverRadiusBlocks + GardenConfig.HillRadius, GardenConfig.TrackRadiusBlocks)));

    private static void WarmSites(int x, int z, int reach)
    {
        foreach (var _ in DungeonPlacement.SitesNear(x, z, reach)) { }
        foreach (var _ in PyramidPlacement.SitesNear(x, z, reach)) { }
        foreach (var _ in JungleShrinePlacement.SitesNear(x, z, reach)) { }
        foreach (var _ in GardenPlacement.SitesNear(x, z, reach)) { }
        for (var cellX = EntSites.CellOf(x - reach); cellX <= EntSites.CellOf(x + reach); cellX++)
        for (var cellZ = EntSites.CellOf(z - reach); cellZ <= EntSites.CellOf(z + reach); cellZ++)
            EntSites.TryGetSite(cellX, cellZ, out _);
    }
}
