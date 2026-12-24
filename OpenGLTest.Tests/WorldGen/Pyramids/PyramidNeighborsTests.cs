using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Dens;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.RailTunnels;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Pyramids;

/// <summary>
/// Nothing else stands in or under a desert pyramid, over the real pyramids of several seeds: no ruin or waystone of a
/// surface ruin beside it, no underground ruin or waystone crypt at any depth under its columns, no outpost (whose shrine
/// may hold a waystone, whose galleries reach far), no railway station and no spider den, so the pyramid's own waystone is
/// the only one in its box and nothing cuts into its rooms.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PyramidNeighborsTests
{
    private static readonly int[] Seeds = [WorldSeed.Default, 42, 9001, 271828];

    // The real pyramids of the current seed near its origin, found the way the world finds them
    private static List<PyramidSite> SitesNearOrigin()
    {
        var sites = new List<PyramidSite>();
        for (var cx = -4; cx <= 4; cx++)
        for (var cz = -4; cz <= 4; cz++)
            if (PyramidPlacement.TryGetSite(cx, cz, out var site))
                sites.Add(site);
        return sites;
    }

    private static bool Meets(PyramidSite s, int minX, int minZ, int maxX, int maxZ) =>
        s.MinX <= maxX && s.MaxX >= minX && s.MinZ <= maxZ && s.MaxZ >= minZ;

    private static bool Meets(PyramidSite s, PlacedStructure p) => Meets(s, p.MinX, p.MinZ, p.MaxX, p.MaxZ);

    // The chunk corners covering a site's box, each candidate cell set asked once
    private static IEnumerable<(int X0, int Z0)> ChunksOf(PyramidSite s)
    {
        for (var x = s.MinX & ~(Chunk.Size - 1); x <= s.MaxX; x += Chunk.Size)
        for (var z = s.MinZ & ~(Chunk.Size - 1); z <= s.MaxZ; z += Chunk.Size)
            yield return (x, z);
    }

    [Fact]
    public void No_ruin_waystone_outpost_station_or_den_stands_in_or_under_a_pyramid()
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        var pyramids = 0;
        try
        {
            TestContent.EnsureLoaded();
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                foreach (var site in SitesNearOrigin())
                {
                    pyramids++;
                    var ruinCells = new HashSet<(int, int)>();
                    var cavernCells = new HashSet<(int, int)>();
                    var denCells = new HashSet<(int, int)>();
                    foreach (var (x0, z0) in ChunksOf(site))
                    {
                        ruinCells.UnionWith(RuinPlacement.CellsReaching(x0, z0, WaystonePlacement.CellReach));
                        cavernCells.UnionWith(OutpostSites.CellsReaching(x0, z0));
                        denCells.UnionWith(SpiderDenSites.CellsReaching(x0, z0));
                    }

                    foreach (var (cellX, cellZ) in ruinCells)
                    {
                        if (WaystonePlacement.TryFindSurface(cellX, cellZ, out var ruin, out var waystone))
                            Assert.False(Meets(site, ruin) || Meets(site, waystone), $"a surface ruin's waystone by {site.Key}");
                        if (WaystonePlacement.TryFindUnderground(cellX, cellZ, out ruin, out waystone))
                            Assert.False(Meets(site, ruin) || Meets(site, waystone), $"a waystone crypt under {site.Key}");
                        if (RuinPlacement.TryRollRuin(StructureKind.Underground, cellX, cellZ, 0, out var hash, out var x, out var z)
                            && RuinPlacement.TryFindUndergroundSite(x, z, hash, out var template, out _))
                            Assert.False(Meets(site, x - template.Half, z - template.Half, x + template.Half, z + template.Half),
                                $"an underground ruin under {site.Key}");
                    }

                    foreach (var (cellX, cellZ) in cavernCells)
                    {
                        if (OutpostSites.TryGetSite(cellX, cellZ, out var outpost))
                            Assert.False(Meets(site, outpost.CenterX - OutpostConfig.Reach, outpost.CenterZ - OutpostConfig.Reach,
                                outpost.CenterX + OutpostConfig.Reach, outpost.CenterZ + OutpostConfig.Reach), $"an outpost under {site.Key}");
                        if (RailNodes.TryGetStation(cellX, cellZ, out var station, out _))
                        {
                            var (minX, minZ, maxX, maxZ) = StationLayout.Footprint(station);
                            Assert.False(Meets(site, minX, minZ, maxX, maxZ), $"a station under {site.Key}");
                        }
                    }

                    foreach (var (cellX, cellZ) in denCells)
                    {
                        if (!SpiderDenSites.TryGetSite(cellX, cellZ, out var den)) continue;
                        var reach = (int)MathF.Ceiling(Math.Max(den.RadiusX, den.RadiusZ));
                        Assert.False(Meets(site, den.CenterX - reach, den.CenterZ - reach, den.CenterX + reach, den.CenterZ + reach),
                            $"a spider den under {site.Key}");
                    }
                }
            }
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
        Assert.True(pyramids > 0, "no pyramid near the origin of any seed to test");
    }
}
