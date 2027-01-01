using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace VoxelEngine.Lod;

/// <summary>
/// The resident far-LOD regions: the keyed table the LodGen workers probe, the flat list the main thread walks, their
/// fade-in, and which of them <see cref="LodCoverPass"/> has to decide again because they or a finer child came, went or
/// faded in. Main thread only, apart from
/// the workers' reads of <see cref="Regions"/>.
/// </summary>
internal sealed class LodRegionSet(ConcurrentDictionary<(int Level, int X, int Z), LodRegion> regions, List<LodRegion> regionList)
{
    internal readonly ConcurrentDictionary<(int Level, int X, int Z), LodRegion> Regions = regions;

    /// <summary>The same regions as <see cref="Regions"/>, flat and unordered (entries are swap-removed through
    /// <see cref="LodRegion.ListIndex"/>).</summary>
    internal readonly List<LodRegion> RegionList = regionList;

    /// <summary>Whether any region's <see cref="LodRegion.CoverDue"/> is set.</summary>
    internal bool HasCoverDue { get; set; }

    /// <summary>Whether any region was still fading in at the last <see cref="AdvanceFades"/> or came since, so blends
    /// with what lies behind it.</summary>
    internal bool AnyFading { get; private set; }

    /// <summary>Advances every region's fade-in by <paramref name="seconds"/>, on screen or not: the main, mirror and
    /// shadow passes share one fade and one cover.</summary>
    internal void AdvanceFades(double seconds)
    {
        AnyFading = false;
        foreach (var region in RegionList)
        {
            if (region.IsFadedIn) continue;
            AnyFading = true;
            region.Lifetime = Math.Min(LodRegion.MAX_LIFETIME, region.Lifetime + seconds);
            if (region.IsFadedIn) MarkParentDue(region);
        }
    }

    // The coarser region over this one hides the quadrant it covers once it has faded in, and shows it again without it
    private void MarkParentDue(LodRegion region)
    {
        if (!Regions.TryGetValue((region.Level + 1, region.X >> 1, region.Z >> 1), out var parent)) return;
        parent.CoverDue = true;
        HasCoverDue = true;
    }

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
    }

    internal void AddRegion((int Level, int X, int Z) key, LodRegion region)
    {
        Regions[key] = region;
        AnyFading |= !region.IsFadedIn;
        region.ListIndex = RegionList.Count;
        RegionList.Add(region);
        region.CoverDue = true;
        HasCoverDue = true;
        MarkParentDue(region);
    }

    /// <summary>Drops a region already taken out of <see cref="Regions"/> from the list.</summary>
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
        MarkParentDue(region);
    }
}
