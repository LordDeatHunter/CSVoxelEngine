using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Shrines;

namespace VoxelEngine.Tests.Support;

/// <summary>Real jungle shrines of the running world, for the tests.</summary>
internal static class ShrineSites
{
    /// <summary>The <paramref name="count"/> shrines found first from the origin outward.</summary>
    internal static List<JungleShrineSite> First(int count)
    {
        var sites = new List<JungleShrineSite>();
        for (var ring = 0; ring <= 8; ring++)
        for (var x = -ring; x <= ring; x++)
        for (var z = -ring; z <= ring; z++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(z)) != ring || !JungleShrinePlacement.TryGetSite(x, z, out var site)) continue;
            sites.Add(site);
            if (sites.Count == count) return sites;
        }
        throw new InvalidOperationException("too few jungle shrines near the origin");
    }
}
