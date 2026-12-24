using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Logics;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// The oasis mini-biome: an irregular but deterministic pond held by its own banks, palms on its land thinning away
/// from the water, flora that thins with distance into the desert, and the palm species itself (an unbranched leaning
/// trunk under a crown of drooping fronds).
/// </summary>
public sealed class OasisTests
{
    public OasisTests() => TestContent.EnsureLoaded();

    // The first few real deep-desert sites from the pure hash (the gate makes them sparse, so the scan walks whole cells)
    private static List<OasisGenerator.Site> Sites(int count)
    {
        var sites = new List<OasisGenerator.Site>();
        for (var cellX = -80; cellX <= 80 && sites.Count < count; cellX++)
        for (var cellZ = -80; cellZ <= 80 && sites.Count < count; cellZ++)
        {
            if (OasisGenerator.SiteOf(cellX, cellZ) is { } site) sites.Add(site);
        }
        Assert.True(sites.Count > 0, "no oasis site found in the scanned cells");
        return sites;
    }

    private static (int Height, int Water) Column(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.WaterLevel[i]);
    }

    [Fact]
    public void AnOasisSiteHoldsItsPondInsideItsFootprint()
    {
        var site = Sites(1)[0];
        Assert.True(OasisGenerator.TryGetCenter(site.X >> WorldFeatureConfig.OasisCellShift,
            site.Z >> WorldFeatureConfig.OasisCellShift, out var cx, out var cz, out var surface));
        Assert.Equal((site.X, site.Z, site.Surface), (cx, cz, surface));

        Assert.True(OasisGenerator.IsPond(site.X, site.Z));
        Assert.True(OasisGenerator.IsOasis(site.X, site.Z));
        // Nothing past the bounding radius belongs to it
        Assert.False(OasisGenerator.IsDisc(site.X + WorldFeatureConfig.OasisRadius + 1, site.Z));
        Assert.False(OasisGenerator.IsDisc(site.X, site.Z - WorldFeatureConfig.OasisRadius - 1));

        // The pond's water stands at the site's surface over a floor below it
        var (height, water) = Column(site.X, site.Z);
        Assert.Equal(site.Surface, water);
        Assert.True(height < water);
    }

    [Fact]
    public void ThePondIsIrregularButDeterministic()
    {
        var sites = Sites(3);
        foreach (var site in sites)
        {
            // The rim swings well in and out round the pond: no circle
            var rims = Enumerable.Range(0, 48).Select(k =>
            {
                var angle = k * MathF.Tau / 48f;
                return site.RimRadius(site.X + (int)MathF.Round(30f * MathF.Cos(angle)),
                    site.Z + (int)MathF.Round(30f * MathF.Sin(angle)));
            }).ToArray();
            Assert.True(rims.Max() > 1.25f * rims.Min(), $"pond at ({site.X},{site.Z}) is near round: {rims.Min()}..{rims.Max()}");
        }

        // The same seed lays the same pond again from a cold cache
        var first = sites[0];
        var edges = new List<float>();
        for (var dx = -12; dx <= 12; dx += 3)
            edges.Add(OasisGenerator.Edge(first, first.X + dx, first.Z + dx / 2));
        OasisGenerator.ResetCache();
        var again = OasisGenerator.SiteOf(first.X >> WorldFeatureConfig.OasisCellShift, first.Z >> WorldFeatureConfig.OasisCellShift)!;
        Assert.NotSame(first, again);
        var k2 = 0;
        for (var dx = -12; dx <= 12; dx += 3)
            Assert.Equal(edges[k2++], OasisGenerator.Edge(again, again.X + dx, again.Z + dx / 2));
    }

    [Fact]
    public void ThePondIsHeldByItsOwnBanks()
    {
        var site = Sites(1)[0];
        var r = WorldFeatureConfig.OasisRadius;
        var pondColumns = 0;
        for (var x = site.X - r; x <= site.X + r; x++)
        for (var z = site.Z - r; z <= site.Z + r; z++)
        {
            if (!OasisGenerator.IsPond(x, z)) continue;
            pondColumns++;
            var (height, water) = Column(x, z);
            Assert.Equal(site.Surface, water);
            Assert.True(height < water, $"pond column ({x},{z}) floor {height} not under its water {water}");
            // Every dry neighbor stands at least level with the water, so no water cell faces open air
            foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
            {
                if (OasisGenerator.IsPond(nx, nz)) continue;
                var (bank, _) = Column(nx, nz);
                Assert.True(bank >= site.Surface, $"bank ({nx},{nz}) at {bank} under the pond's water {site.Surface}");
            }
        }
        // A lake, not a puddle
        Assert.True(pondColumns > 100, $"only {pondColumns} pond columns");
    }

    [Fact]
    public void PalmsStandOnTheLandRoundThePond()
    {
        var palms = 0;
        foreach (var site in Sites(3))
        {
            var r = WorldFeatureConfig.OasisRadius;
            for (var x = site.X - r; x <= site.X + r; x++)
            for (var z = site.Z - r; z <= site.Z + r; z++)
            {
                if (!TreeGenerator.TryGetTree(x, z, out var species, out var baseY)) continue;
                if (species.Name != "palm") continue;
                palms++;
                Assert.False(OasisGenerator.IsPond(x, z), $"palm at ({x},{z}) roots in the pond");
                Assert.True(OasisGenerator.PalmShare(x, z) > 0f);
                Assert.True(baseY > site.Surface, $"palm at ({x},{z}) stands at {baseY}, not over the water {site.Surface}");
            }
        }
        Assert.True(palms >= 6, $"only {palms} palms round three oases");
    }

    [Fact]
    public void PapyrusStandsInEveryPondsShallowsAmongTheReeds()
    {
        foreach (var site in Sites(3))
        {
            var papyrus = 0;
            var reeds = 0;
            var r = WorldFeatureConfig.OasisRadius;
            for (var x = site.X - r; x <= site.X + r; x++)
            for (var z = site.Z - r; z <= site.Z + r; z++)
            {
                if (OasisFlora.IsPapyrus(x, z))
                {
                    papyrus++;
                    Assert.True(OasisGenerator.IsPond(x, z), $"papyrus at ({x},{z}) stands outside the pond");
                }
                else if (OasisFlora.IsReedy(x, z)) reeds++;
            }
            Assert.True(papyrus > 0 && reeds > 0, $"the oasis at ({site.X},{site.Z}) has {papyrus} papyrus and {reeds} reeds");
        }
    }

    [Fact]
    public void TheGreeneryThinsWithDistanceFromThePond()
    {
        // Plants per land column in three rings by lushness: the green ring, the fade's greener half, its outer half
        var planted = new int[3];
        var land = new int[3];
        foreach (var site in Sites(3))
        {
            var r = WorldFeatureConfig.OasisRadius;
            for (var x = site.X - r; x <= site.X + r; x++)
            for (var z = site.Z - r; z <= site.Z + r; z++)
            {
                if (!OasisGenerator.TryGetSite(x, z, out var at) || at != site) continue;
                if (OasisGenerator.Edge(site, x, z) < 0f || OasisGenerator.IsBank(site, x, z)) continue;
                var lush = OasisGenerator.Lushness(site, x, z);
                var ring = lush >= 0.999f ? 0 : lush >= 0.5f ? 1 : 2;
                land[ring]++;
                if (OasisFlora.PlantAt(site, x, z) != OasisFlora.Kind.None) planted[ring]++;
            }

            // Lushness never rises walking out from the rim (the rounding of a ray to columns shifts its heading a
            // hair, so the green ring's lobes may lift it a little)
            for (var k = 0; k < 16; k++)
            {
                var angle = k * MathF.Tau / 16f;
                var last = 1f;
                for (var d = 0; d <= r; d++)
                {
                    var x = site.X + (int)MathF.Round(d * MathF.Cos(angle));
                    var z = site.Z + (int)MathF.Round(d * MathF.Sin(angle));
                    if (OasisGenerator.Edge(site, x, z) < 0f) continue;
                    var lush = OasisGenerator.Lushness(site, x, z);
                    Assert.True(lush <= last + 0.03f, $"lushness rises to {lush} at ({x},{z})");
                    last = lush;
                }
            }
        }

        var density = Enumerable.Range(0, 3).Select(i => planted[i] / (float)Math.Max(1, land[i])).ToArray();
        Assert.True(density[0] > density[1] && density[1] > density[2],
            $"flora density does not fall off: {string.Join(", ", density)}");
        // And none at all past the footprint
        var s = Sites(1)[0];
        Assert.False(OasisGenerator.TryGetSite(s.X + WorldFeatureConfig.OasisRadius + 1, s.Z, out _));
    }

    [Fact]
    public void ThePalmIsAnOasisOnlySpeciesWithAFrondCrown()
    {
        var palm = TreeSpeciesRegistry.Require("palm");
        Assert.NotNull(palm.Worldgen);
        Assert.True(palm.Worldgen!.Oasis, "the palm is not marked oasis-only");
        Assert.True(palm.HasLeaves);
        Assert.Equal(LeafClusterShape.Frond, palm.LeafShape);

        // An oasis-only species never rides the ordinary biome table: no desert column outside a footprint roots it
        for (var x = -600; x <= 600; x += 7)
        for (var z = -600; z <= 600; z += 7)
        {
            if (OasisGenerator.IsDisc(x, z)) continue;
            if (!TreeGenerator.TryGetTree(x, z, out var species, out _)) continue;
            Assert.NotEqual("palm", species.Name);
        }
    }

    [Fact]
    public void APalmIsOneLeaningTrunkUnderDroopingFronds()
    {
        var palm = TreeSpeciesRegistry.Require("palm");
        var heights = new HashSet<int>();
        var leaned = 0;
        for (var k = 0; k < 24; k++)
        {
            int x = k * 37, z = -k * 53;
            var space = new VirtualTreeSpace(static (_, _) => 0);
            var graph = TreeGrower.GrowToMaturity(palm, x, 1, z, space, 1337);

            // One unbranched trunk: every growth node continues at most once, so the top is its only tip
            var tips = 0;
            var top = -1;
            for (var i = 0; i < graph.Count; i++)
            {
                if (graph[i].IsFeature) continue;
                var children = 0;
                for (var dir = 0; dir < TreeDirections.Count; dir++)
                {
                    var c = graph.ChildIn(i, dir);
                    if (c >= 0 && !graph[c].IsFeature) children++;
                }
                Assert.True(children <= 1, $"palm at ({x},{z}) forks");
                if (children == 0) { tips++; top = i; }
            }
            Assert.Equal(1, tips);
            Assert.True(LeafCluster.IsLeader(graph, top), "the crown does not sit on a straight-up tip");

            // The lean stays within its step bound
            var lean = Math.Max(Math.Abs(graph[top].X - x), Math.Abs(graph[top].Z - z));
            Assert.True(lean <= PalmGrowthLogic.MaxLeanSteps);
            if (lean > 0) leaned++;
            heights.Add(graph[top].Y - 1);

            // The fronds droop: leaves hang below the tip, out past the trunk
            var cells = TreeRasterizer.Rasterize(graph, palm, space, out var woodCount);
            var leaves = cells.Skip(woodCount).Where(c => c.Block == palm.LeavesId).ToList();
            Assert.Contains(leaves, c => c.Y < graph[top].Y - 1
                                         && Math.Max(Math.Abs(c.X - graph[top].X), Math.Abs(c.Z - graph[top].Z)) >= 4);
        }
        // Varied: most palms lean and their heights differ
        Assert.True(leaned >= 12, $"only {leaned} of 24 palms lean");
        Assert.True(heights.Count >= 3, $"palm heights barely vary: {string.Join(", ", heights)}");
    }

    [Fact]
    public void TheFrondShapeIsNestedInItsRadius()
    {
        // Every shape must be nested in its radius: an offset inside the fronds at r is inside them at every larger
        // radius, which keeps the decay manager's full-radius offset table exact
        for (var radius = 1; radius < 8; radius++)
        for (var dx = -8; dx <= 8; dx++)
        for (var dy = -8; dy <= 8; dy++)
        for (var dz = -8; dz <= 8; dz++)
        {
            if (!LeafCluster.InShape(LeafClusterShape.Frond, radius, dx, dy, dz)) continue;
            Assert.True(LeafCluster.InShape(LeafClusterShape.Frond, radius + 1, dx, dy, dz),
                $"({dx},{dy},{dz}) inside the fronds at {radius} but not at {radius + 1}");
            // and within the scan window every consumer walks (dy from -radius)
            Assert.True(dy >= -radius && Math.Max(Math.Abs(dx), Math.Abs(dz)) <= radius);
        }

        // A frond's leaf a block further out never holds more hydration than one nearer the tip
        var palm = TreeSpeciesRegistry.Require("palm");
        for (var run = 1; run < palm.LeafRadius; run++)
        {
            var near = LeafCluster.FrondProfile(run).High;
            var far = LeafCluster.FrondProfile(run + 1).High;
            Assert.True(LeafCluster.HydrationFromTip(palm, palm.LeafRadius, true, run, near, 0)
                        > LeafCluster.HydrationFromTip(palm, palm.LeafRadius, true, run + 1, far, 0));
            Assert.True(far <= near, "a frond climbs again after drooping");
        }
    }
}
