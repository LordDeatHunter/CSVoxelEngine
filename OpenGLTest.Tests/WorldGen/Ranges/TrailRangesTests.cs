using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>
/// The trailed ranges' rules (<see cref="TrailRanges"/>): absent on Legacy worlds and in the spawn clearing; higher than any
/// other land and still under the sky's cloud sea; never in a craggy range's place unless they are great; a trail on each
/// that is walked by single steps from its foot to near the top, wide enough, with headroom under a thick roof where it is
/// carved; no loose rock, no tree, snow or cloud on it; and the same ground whatever order it is asked in.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TrailRangesTests
{
    // Rows a player and a jump need over a floor
    private const int Room = 4;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<TrailRangeSite> Sites(TrailRangeLattice lattice, int span = 5)
    {
        var sites = new List<TrailRangeSite>();
        for (var gx = -span; gx < span; gx++)
        for (var gz = -span; gz < span; gz++)
            if (lattice.SiteAt(gx, gz) is { } site) sites.Add(site);
        Assert.NotEmpty(sites);
        return sites.OrderBy(s => s.Body.X * s.Body.X + s.Body.Z * s.Body.Z).ToList();
    }

    // Two great ranges and three of the others
    private static List<TrailRangeSite> SomeSites() =>
        Sites(TrailRanges.Great).Take(2).Concat(Sites(TrailRanges.Mid).Take(3)).ToList();

    private static ColumnData ColumnAt(int x, int z) => ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);

    private static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    // The columns a trail's own floor covers, with its row there
    private static Dictionary<(int X, int Z), int> Treads(RangeTrail trail)
    {
        var treads = new Dictionary<(int X, int Z), int>();
        const int around = (int)TrailRangeConfig.MaxHalfWidth + 1;
        foreach (var node in trail.Nodes)
            for (var x = (int)MathF.Floor(node.X) - around; x <= node.X + around; x++)
            for (var z = (int)MathF.Floor(node.Z) - around; z <= node.Z + around; z++)
                if (trail.TryNearest(x, z, around, out var point) && point.Past <= 0f)
                    treads[(x, z)] = (int)MathF.Floor(point.Y);
        return treads;
    }

    private static CraggyColumn At(float x, float z) => TrailRanges.Sample(x, z, ClimateAt(x, z));

    private static CraggyClimate ClimateAt(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        ocean = MathF.Max(ocean, BiomeClassifier.PreIslandOceanWeight(x, z));
        return new CraggyClimate(ocean, desert, BiomeClassifier.WetlandWeight(x, z, ocean), biome);
    }

    [Fact]
    public void ThereIsNoneOnLegacyOrInTheSpawnClearing()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -6000; x <= 6000; x += 97)
            for (var z = -6000; z <= 6000; z += 101)
                Assert.False(At(x, z).Exists);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            const int clear = (int)WorldGenerationConfig.DynamicReliefSpawnClearStart;
            for (var x = -clear; x <= clear; x += 9)
            for (var z = -clear; z <= clear; z += 9)
                if (x * x + z * z <= clear * clear) Assert.False(At(x, z).Exists);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void AGreatRangeStandsThroughTheCloudsAndStaysUnderTheSkys()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites(TrailRanges.Great).Take(3))
            {
                var body = site.Body;
                var top = 0;
                for (var along = -body.HalfLength; along <= body.HalfLength; along += 7f)
                for (var aside = -15f; aside <= 15f; aside += 5f)
                {
                    var (x, z) = body.CrestPoint(along, aside);
                    top = Math.Max(top, ColumnAt((int)x, (int)z).Heights[Index((int)x, (int)z)]);
                }
                Assert.True(top > WorldGenerationConfig.CloudSlabTopY, $"{body.X:F0} {body.Z:F0} tops out at {top}");
                Assert.True(top < SkyIslandConfig.CloudSeaBottomY, $"{body.X:F0} {body.Z:F0} reaches the sky's clouds: {top}");
            }
        });
    }

    [Fact]
    public void OnlyAGreatRangeTakesACraggyRangesPlace()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites(TrailRanges.Mid))
                for (var along = -site.Body.HalfLength; along <= site.Body.HalfLength; along += 20f)
                {
                    var (x, z) = site.Body.CrestPoint(along);
                    Assert.False(CraggyRanges.IsNear(x, z, 0f));
                    Assert.False(TrailRanges.Great.IsNear(x, z, 0f));
                }
            foreach (var site in Sites(TrailRanges.Great))
                for (var along = -site.Body.HalfLength; along <= site.Body.HalfLength; along += 20f)
                {
                    var (x, z) = site.Body.CrestPoint(along);
                    Assert.False(CraggyRanges.IsNear(x, z, 0f));
                }
        });
    }

    [Fact]
    public void ATrailIsWalkedByStepsOfABlockFromTheFootToNearTheTop()
    {
        WithDynamic(() =>
        {
            foreach (var site in SomeSites())
            foreach (var trail in site.Trails)
            {
                var treads = Treads(trail);
                foreach (var ((x, z), row) in treads)
                {
                    var (column, i) = (ColumnAt(x, z), Index(x, z));
                    Assert.True(column.IsFilledSolid(i, row), $"no floor at {x}, {row}, {z}");
                    for (var y = row + 1; y <= row + Room; y++)
                        Assert.False(column.IsFilledSolid(i, y), $"blocked at {x}, {y}, {z}");
                }

                (int X, int Z) CellOf(TrailNode node) => ((int)MathF.Floor(node.X), (int)MathF.Floor(node.Z));
                var start = CellOf(trail.Nodes[0]);
                var seen = new HashSet<(int X, int Z)> { start };
                var open = new Stack<(int X, int Z)>([start]);
                while (open.TryPop(out var c))
                    foreach (var next in new[] { (c.X + 1, c.Z), (c.X - 1, c.Z), (c.X, c.Z + 1), (c.X, c.Z - 1) })
                        if (treads.TryGetValue(next, out var row) && Math.Abs(row - treads[c]) <= 1 && seen.Add(next))
                            open.Push(next);
                Assert.Contains(CellOf(trail.Nodes[^1]), seen);
                Assert.Equal(treads.Count, seen.Count);

                // Up most of the mountain, and three blocks wide or more all the way
                var body = site.Body;
                Assert.True(trail.Nodes[^1].Y - trail.Nodes[0].Y > 0.5f * body.Crest.Max());
                foreach (var node in trail.Nodes)
                    Assert.True(2f * node.Half >= 3f, $"narrow at {node.X:F0}, {node.Z:F0}");
            }
        });
    }

    [Fact]
    public void TrailsAreCarvedUnderAThickRoofInSomeStretchesAndStandOutInOthers()
    {
        WithDynamic(() =>
        {
            int carved = 0, open = 0, extruding = 0;
            foreach (var site in SomeSites())
            foreach (var trail in site.Trails)
            {
                extruding += trail.Nodes.Count(n => n.Extrude > 0.8f);
                foreach (var ((x, z), row) in Treads(trail))
                {
                    var (column, i) = (ColumnAt(x, z), Index(x, z));
                    if (column.Heights[i] <= row) { open++; continue; }
                    carved++;
                    // Solid from the ceiling to the surface over it, and a few blocks of it
                    var ceiling = row + 1;
                    while (!column.IsFilledSolid(i, ceiling)) ceiling++;
                    Assert.True(column.Heights[i] - ceiling + 1 >= TrailRangeConfig.MinRoof, $"thin roof at {x}, {ceiling}, {z}");
                    for (var y = ceiling; y <= column.Heights[i]; y++) Assert.True(column.IsFilledSolid(i, y));
                }
            }
            Assert.True(carved > 0 && extruding > 0 && open > carved);
        });
    }

    [Fact]
    public void NoRockFloatsOverATrail()
    {
        WithDynamic(() =>
        {
            foreach (var site in SomeSites())
            {
                var carved = site.Trails[0].Nodes.Where(n => n.Carve > 0.8f).ToList();
                if (carved.Count == 0) continue;
                LooseRock.AssertNone((int)carved[0].X, (int)carved[0].Z);
                LooseRock.AssertNone((int)carved[^1].X, (int)carved[^1].Z);
            }
        });
    }

    [Fact]
    public void WhereTwoFeetMeetNeitherCutsIntoTheOther()
    {
        WithDynamic(() =>
        {
            var met = 0;
            foreach (var site in Sites(TrailRanges.Great).Concat(Sites(TrailRanges.Mid)))
            {
                var reach = (int)site.Body.Reach;
                for (var x = (int)site.Body.X - reach; x <= site.Body.X + reach; x += 13)
                for (var z = (int)site.Body.Z - reach; z <= site.Body.Z + reach; z += 13)
                {
                    if (!CraggyRanges.IsNear(x, z, 0f)) continue;
                    const float land = 20f;
                    var climate = ClimateAt(x, z);
                    var craggy = CraggyRanges.Sample(x, z, climate);
                    var trailed = TrailRanges.Sample(x, z, climate);
                    // A trail keeps its own floor, whatever stands round it
                    if (!craggy.Exists || !trailed.Exists || trailed.Hold > 0f) continue;
                    met++;
                    Assert.Equal(MathF.Max(craggy.Apply(land), trailed.Apply(land)),
                        RangeSites.Sample(x, z, land, climate).Apply(land));
                }
            }
            Assert.True(met > 0);
        });
    }

    [Fact]
    public void NothingBlocksATrailInTheGeneratedWorld()
    {
        WithDynamic(() =>
        {
            var cells = new GeneratedCells();
            // A vine may hang from the rock over it: it is walked through
            ushort[] open = [BlockType.Air, ContentRegistry.RequireBlock("cliff_vine").Id, ContentRegistry.RequireBlock("jungle_vine").Id];
            foreach (var site in SomeSites())
            {
                var treads = Treads(site.Trails[0]).ToList();
                for (var n = 0; n < treads.Count; n += 23)
                {
                    var ((x, z), row) = treads[n];
                    Assert.True(cells.IsSolid(x, row, z), $"no floor at {x}, {row}, {z}");
                    for (var y = row + 1; y <= row + Room; y++)
                        Assert.Contains(cells.Cell(x, y, z).Id, open);
                }
            }
        });
    }

    [Fact]
    public void TheCloudsPartRoundAGreatRange()
    {
        WithDynamic(() =>
        {
            var high = 0;
            foreach (var site in Sites(TrailRanges.Great).Take(3))
            {
                var reach = (int)site.Body.Reach;
                for (var dx = -reach; dx <= reach; dx += 9)
                for (var dz = -reach; dz <= reach; dz += 9)
                {
                    int x = (int)site.Body.X + dx, z = (int)site.Body.Z + dz;
                    if (ColumnAt(x, z).Heights[Index(x, z)] < WorldGenerationConfig.CloudSlabBottomY) continue;
                    high++;
                    Assert.False(CloudPatchGenerator.TryGetColumn(x, z, out _, out _), $"cloud in the rock at {x}, {z}");
                }
            }
            Assert.True(high > 0);
        });
    }

    [Fact]
    public void NoTreeStandsInTheClouds()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites(TrailRanges.Great).Take(2))
                for (var along = -site.Body.HalfLength; along <= site.Body.HalfLength; along += 5f)
                for (var aside = -60f; aside <= 60f; aside += 6f)
                {
                    var (x, z) = site.Body.CrestPoint(along, aside);
                    if (ColumnAt((int)x, (int)z).Heights[Index((int)x, (int)z)] < WorldGenerationConfig.CloudSlabBottomY) continue;
                    Assert.False(TreeGenerator.TryGetTree((int)x, (int)z, out _, out _), $"a tree at {x:F0}, {z:F0}");
                }
        });
    }

    [Fact]
    public void ARangeIsTheSameWhateverOrderItIsAskedIn()
    {
        WithDynamic(() =>
        {
            var columns = SomeSites().SelectMany(s =>
                from dx in Enumerable.Range(-12, 25)
                from dz in Enumerable.Range(-12, 25)
                select (X: s.Body.X + dx * 29f, Z: s.Body.Z + dz * 29f)).ToList();
            var forward = columns.Select(c => At(c.X, c.Z)).ToList();
            Assert.Contains(forward, c => c.Exists);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = columns.Count - 1; i >= 0; i--)
                Assert.Equal(forward[i], At(columns[i].X, columns[i].Z));
        });
    }
}
