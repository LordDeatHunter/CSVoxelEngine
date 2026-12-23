using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>A species' hanging vines: grown with the tree, each cell held up by the cell over it.</summary>
public sealed class TreeVineTests
{
    private static readonly (int X, int Z)[] Roots = [(0, 0), (37, -12), (-200, 91), (120, 40), (-77, -310)];

    public TreeVineTests() => TestContent.EnsureLoaded();

    private static IEnumerable<TreeSpecies> VinySpecies => TreeSpeciesRegistry.All.Where(s => s.VineId != 0);

    [Fact]
    public void EveryVineHangsFromALeafOrAVineOfItsOwnTree()
    {
        Assert.NotEmpty(VinySpecies);
        foreach (var species in VinySpecies)
        {
            var vines = 0;
            foreach (var (x, z) in Roots.Concat(Enumerable.Range(1, 40).Select(i => (i * 53, i * -29))))
            {
                if (vines > 0 && !Roots.Contains((x, z)))
                    break;
                var space = new VirtualTreeSpace((_, _) => 0);
                var graph = TreeGrower.GrowToMaturity(species, x, 1, z, space, 1337);
                var cells = TreeRasterizer.Rasterize(graph, species, space, out var woodCount);
                var byCell = cells.ToDictionary(c => (c.X, c.Y, c.Z), c => c.Block);

                for (var i = woodCount; i < cells.Count; i++)
                {
                    var c = cells[i];
                    if (c.Block != species.VineId)
                    {
                        // The vines come after every leaf
                        Assert.Equal(0, cells.Skip(woodCount).Take(i - woodCount).Count(v => v.Block == species.VineId));
                        continue;
                    }
                    vines++;
                    Assert.True(byCell.TryGetValue((c.X, c.Y + 1, c.Z), out var above),
                        $"{species.Name}: a vine at ({c.X}, {c.Y}, {c.Z}) hangs from nothing");
                    Assert.True(species.IsOwnLeaf(above) || above == species.VineId,
                        $"{species.Name}: a vine hangs from block {above}, not a leaf or a vine");
                    if (species.VineUnderFruit && above != species.VineId)
                        Assert.True(above == species.FruitLeavesId, $"{species.Name}: a vine hangs from a plain leaf");
                    Assert.True(c.Y > graph.RootY, $"{species.Name}: a vine reached the root's level");
                }
            }
            Assert.True(vines > 0, $"{species.Name} names vines but grew none");
        }
    }

    [Fact]
    public void VinesStopAtAnObstacle()
    {
        var species = VinySpecies.First();
        // A floor just under the crown: every vine must stop above it
        var graph = TreeGrower.GrowToMaturity(species, 0, 1, 0, new VirtualTreeSpace((_, _) => 0), 1337);
        var lowestLeaf = TreeRasterizer.Rasterize(graph, species, new VirtualTreeSpace((_, _) => 0))
            .Where(c => c.Block == species.LeavesId).Min(c => c.Y);
        var shelf = new ShelfSpace(lowestLeaf - 2);
        foreach (var c in TreeRasterizer.Rasterize(graph, species, shelf).Where(c => c.Block == species.VineId))
            Assert.True(c.Y > shelf.Top, $"{species.Name}: a vine grew into the obstacle at y {c.Y}");
    }

    /// <summary>Open air but for a one-block shelf at <see cref="Top"/> (and the ground at 0).</summary>
    private sealed class ShelfSpace(int top) : ITreeSpace
    {
        public int Top => top;
        public bool IsFree(int x, int y, int z) => y > 0 && y != top;
    }
}
