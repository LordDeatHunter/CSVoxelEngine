using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Ground;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// What stands on the ground of a Dynamic world's islands: the biome of balancing stones is the smallest but never rare; a
/// stone stands on its ground in one piece, in open air, and is the same after a cache reset; the trees of a cell share no
/// cell with each other or a stone and root in turf; woods stand thicker than plains; even a small island bears something;
/// and a landmass's ponds hold their water.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyGroundFeatureTests : IDisposable
{
    public SkyGroundFeatureTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static List<BalancingStone> Stones(int count)
    {
        var found = new List<BalancingStone>();
        for (var ring = 0; ring < 160 && found.Count < count; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            for (var storey = 0; storey < SkyStoreys.Live && found.Count < count; storey++)
                if (BalancingStones.StoneOf(cx, cz, storey) is { } stone) found.Add(stone);
        }

        Assert.Equal(count, found.Count);
        return found;
    }

    [Fact]
    public void TheBalancingStonesAreTheSmallestBiomeAndNeverRare()
    {
        var counts = new int[Enum.GetValues<SkyBiome>().Length];
        for (var x = -6000; x < 6000; x += 60)
        for (var z = -6000; z < 6000; z += 60)
            counts[(int)SkyBiomes.At(x, z)]++;
        var stones = counts[(int)SkyBiome.BalancingStones];
        Assert.True(stones < counts[(int)SkyBiome.Meadow] / 2 && stones < counts[(int)SkyBiome.FrostHighland] / 2, string.Join("/", counts));
        Assert.True(stones > counts.Sum() / 20, $"{stones} of {counts.Sum()} columns");
    }

    [Fact]
    public void AStoneStandsOnItsGroundInOnePieceInOpenAir()
    {
        foreach (var stone in Stones(150))
        {
            var cells = stone.Cells.Select(c => (c.X, c.Y, c.Z)).ToHashSet();
            foreach (var (x, y, z) in cells)
            {
                Assert.True(Math.Max(Math.Abs(x - stone.X), Math.Abs(z - stone.Z)) <= SkyGroundConfig.StoneReach);
                Assert.True(y - stone.Ground <= SkyGroundConfig.StoneMaxHeight);
                Assert.False(BlockType.IsSolid(SkyIslandGenerator.BlockAt(x, y, z)), $"a stone in the ground at ({x}, {y}, {z})");
            }

            // Walk from every cell that rests on the island over touching cells, corners included: nothing is left over
            var open = new Stack<(int X, int Y, int Z)>(cells.Where(c => BlockType.IsSolid(SkyIslandGenerator.BlockAt(c.X, c.Y - 1, c.Z))));
            Assert.NotEmpty(open);
            while (open.TryPop(out var at))
            {
                if (!cells.Remove(at)) continue;
                for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                for (var dz = -1; dz <= 1; dz++)
                    open.Push((at.X + dx, at.Y + dy, at.Z + dz));
            }

            Assert.True(cells.Count == 0, $"{cells.Count} cells of the stone at ({stone.X}, {stone.Ground}, {stone.Z}) hover");
        }
    }

    [Fact]
    public void StonesAndTreesAreTheSameAfterACacheReset()
    {
        var stones = Stones(20);
        var trees = TreesNear(12).Take(20).ToList();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.Equal(stones.SelectMany(s => s.Cells), Stones(20).SelectMany(s => s.Cells));
        Assert.Equal(trees.SelectMany(t => t.Shape.Cells), TreesNear(12).Take(20).SelectMany(t => t.Shape.Cells));
    }

    private static IEnumerable<(TreeBatches.TreeShape Shape, int Cx, int Cz, int Storey)> TreesNear(int reach)
    {
        for (var cx = -reach; cx <= reach; cx++)
        for (var cz = -reach; cz <= reach; cz++)
        for (var storey = 0; storey < SkyStoreys.Live; storey++)
            foreach (var tree in SkyTrees.TreesOf(cx, cz, storey))
                yield return (tree, cx, cz, storey);
    }

    [Fact]
    public void TreesRootInTurfAndShareNoCellWithEachOtherOrAStone()
    {
        var turf = ContentRegistry.RequireBlock("sky_grass").Id;
        var crowded = 0;
        // Round a few stones too, where there is something to grow round
        var cells = TreesNear(14).Select(t => (t.Cx, t.Cz, t.Storey))
            .Concat(Stones(60).Select(s => (SkyTrees.CellOf(s.X), SkyTrees.CellOf(s.Z), 0))).ToHashSet();
        foreach (var (cx, cz, storey) in cells)
        {
            var taken = new HashSet<long>();
            BalancingStones.CollectCells(cx * SkyIslandConfig.SkyTreeCellBlocks, cz * SkyIslandConfig.SkyTreeCellBlocks,
                SkyIslandConfig.SkyTreeCellBlocks, storey, taken);
            var trees = SkyTrees.TreesOf(cx, cz, storey);
            if (trees.Length > 1) crowded++;
            foreach (var tree in trees)
            {
                Assert.Equal(turf, SkyIslandGenerator.BlockAt(tree.X, tree.BaseY - 1, tree.Z));
                foreach (var cell in tree.Cells)
                    Assert.True(taken.Add(CellKey.Pack(cell.X, cell.Y, cell.Z)), $"two trees or a stone at ({cell.X}, {cell.Y}, {cell.Z})");
            }
        }

        Assert.True(crowded > 0, "no cell holds two trees: no wood anywhere");
    }

    private static List<SkyIsland> Islands(int reach)
    {
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(-reach, -reach, reach, reach, islands);
        return islands;
    }

    [Fact]
    public void WoodsStandThickerThanPlains()
    {
        int woodCells = 0, woodTrees = 0, plainCells = 0, plainTrees = 0;
        for (var cx = -70; cx <= 70; cx++)
        for (var cz = -70; cz <= 70; cz++)
        {
            int x = cx * SkyIslandConfig.SkyTreeCellBlocks + 8, z = cz * SkyIslandConfig.SkyTreeCellBlocks + 8;
            if (!SkyIslandGenerator.TryGetColumn(x, z, out var island, out _, out var top) || SkyWoods.IsSmall(island)
                || SkyBiomes.OfColumn(island, x, z) != SkyBiome.Meadow) continue;
            var woods = SkyWoods.At(island, x, z);
            var trees = SkyTrees.TreesOf(cx, cz, SkyStoreys.OfHeight(top)).Length;
            if (woods > 0.9f) (woodCells, woodTrees) = (woodCells + 1, woodTrees + trees);
            else if (woods < 0.1f) (plainCells, plainTrees) = (plainCells + 1, plainTrees + trees);
        }

        Assert.True(woodCells > 10 && plainCells > 10, $"{woodCells} cells of wood, {plainCells} of plain");
        Assert.True(woodTrees / (float)woodCells > 2f * plainTrees / plainCells, $"{woodTrees}/{woodCells} against {plainTrees}/{plainCells}");
    }

    [Fact]
    public void HardlyAnIslandOfTheMeadowsIsBare()
    {
        int islands = 0, bare = 0;
        foreach (var island in Islands(350))
        {
            if (island.Plan is not { } plan || plan.Body.Biome != SkyBiome.Meadow) continue;
            islands++;
            var body = plan.Body;
            var bears = false;
            for (var x = body.MinX; x <= body.MaxX && !bears; x++)
            for (var z = body.MinZ; z <= body.MaxZ && !bears; z++)
                bears = body.TryTop(x, z, out var span) && SkyIslandGenerator.BlockAt(x, span.Water + 1, z) != BlockType.Air;
            if (!bears) bare++;
        }

        Assert.True(islands > 20);
        Assert.True(bare <= islands / 20, $"{bare} of {islands} islands bear nothing");
    }

    [Fact]
    public void ALandmassPondHoldsItsWater()
    {
        int ponds = 0, water = 0;
        foreach (var land in Islands(3000).Where(i => i.IsLandmass))
        {
            var reach = (int)land.Radius;
            for (var cx = SkyPonds.CellOf((int)land.CenterX - reach); cx <= SkyPonds.CellOf((int)land.CenterX + reach) && ponds < 12; cx++)
            for (var cz = SkyPonds.CellOf((int)land.CenterZ - reach); cz <= SkyPonds.CellOf((int)land.CenterZ + reach) && ponds < 12; cz++)
            {
                if (SkyPonds.PondAt(land, cx, cz) is not { } pond) continue;
                ponds++;
                var r = (int)pond.Radius + 1;
                for (var x = pond.X - r; x <= pond.X + r; x++)
                for (var z = pond.Z - r; z <= pond.Z + r; z++)
                {
                    if (!SkyIslandGenerator.TryGetColumn(land, x, z, out var bottom, out var top, out var level) || level == top) continue;
                    water++;
                    Assert.True(bottom < top, "a pond without a bed");
                    foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
                    {
                        Assert.True(SkyIslandGenerator.TryGetColumn(land, nx, nz, out _, out _, out var beside), $"open sky beside the water at ({nx}, {nz})");
                        Assert.True(beside >= level, $"the pond at ({x}, {level}, {z}) spills into ({nx}, {nz})");
                    }
                }
            }
        }

        Assert.True(ponds > 0 && water > 0);
    }
}
