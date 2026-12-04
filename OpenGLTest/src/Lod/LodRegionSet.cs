using System.Collections.Concurrent;
using System.Collections.Generic;

namespace VoxelEngine.Lod;

/// <summary>
/// The resident far-LOD regions: the keyed table the LodGen workers probe, the flat list the main thread walks, and a
/// version every add and remove bumps so <see cref="LodCoverPass"/> knows when to re-run. Main thread only, apart from
/// the workers' reads of <see cref="Regions"/>.
/// </summary>
internal sealed class LodRegionSet(ConcurrentDictionary<(int Level, int X, int Z), LodRegion> regions, List<LodRegion> regionList)
{
    internal readonly ConcurrentDictionary<(int Level, int X, int Z), LodRegion> Regions = regions;

    /// <summary>The same regions as <see cref="Regions"/>, flat and unordered (entries are swap-removed through
    /// <see cref="LodRegion.ListIndex"/>).</summary>
    internal readonly List<LodRegion> RegionList = regionList;

    private int _version;

    internal int Version => _version;

    internal void BumpVersion() => _version++;

    /// <summary>Disposes and forgets every region (the regions half of <see cref="LodManager.ReleaseAll"/>).</summary>
    internal void ReleaseRegions()
    {
        foreach (var region in RegionList)
        {
            region.ListIndex = -1;
            region.Dispose();
        }

        Regions.Clear();
        RegionList.Clear();
        _version++;
    }

    internal void AddRegion((int Level, int X, int Z) key, LodRegion region)
    {
        Regions[key] = region;
        region.ListIndex = RegionList.Count;
        RegionList.Add(region);
        _version++;
    }

    internal void RemoveRegion(LodRegion region)
    {
        var index = region.ListIndex;
        if (index < 0) return;

        var last = RegionList.Count - 1;
        if (index != last)
        {
            var moved = RegionList[last];
            RegionList[index] = moved;
            moved.ListIndex = index;
        }

        RegionList.RemoveAt(last);
        region.ListIndex = -1;
        _version++;
    }
}
