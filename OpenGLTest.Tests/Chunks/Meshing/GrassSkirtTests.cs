using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The blades hanging off a turf block's open sides (<c>GrassSkirt</c>): one skirt a side, hinged at the block's top edge
/// and swung out over the side below; none where a neighbor closes the side or a fluid stands against it; and the greedy
/// pass and the per-voxel replay hang the very same ones. They come and go with the leaf fringe (<see cref="LeafStyle"/>), so
/// this runs alone: the style is process-wide.
/// </summary>
[Collection("Leaf style")]
public sealed class GrassSkirtTests : IDisposable
{
    // One side's skirt is a quad seen from both sides
    private const int VerticesPerSkirt = 8;
    private static readonly Vector3 Cell = new(8, 8, 8);

    public GrassSkirtTests() => TestContent.EnsureLoaded();

    public void Dispose() => LeafStyle.Current = LeafStyle.Fancy;

    private static List<BlockType> SkirtBlocks()
    {
        var blocks = BlockType.Types.Values.Where(t => t.HasSkirt).ToList();
        Assert.NotEmpty(blocks);
        return blocks;
    }

    private static List<Vertex> SkirtVertices(BlockType type, bool greedy, Vector3 cell,
        params (Vector3 Cell, ushort Id, byte State)[] others)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        center.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, type.Id, 0);
        foreach (var (at, id, state) in others)
            center.SetBlockRaw((int)at.X, (int)at.Y, (int)at.Z, id, state);
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        return mesh.Vertices.Where(v => v.Layer == type.SkirtTile).ToList();
    }

    private static int SkirtsBeside(string neighbor, byte state = 0)
    {
        var grass = ContentRegistry.RequireBlock("grass");
        var beside = (Cell + Vector3.UnitX, ContentRegistry.RequireBlock(neighbor).Id, state);
        var greedy = SkirtVertices(grass, true, Cell, [beside]).Count;
        Assert.Equal(SkirtVertices(grass, false, Cell, [beside]).Count, greedy);
        Assert.Equal(0, greedy % VerticesPerSkirt);
        return greedy / VerticesPerSkirt;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALoneTurfBlockHangsASkirtOverEachOfItsFourSides(bool greedy)
    {
        foreach (var type in SkirtBlocks())
        {
            var skirts = SkirtVertices(type, greedy, Cell);
            Assert.Equal(4 * VerticesPerSkirt, skirts.Count);
            var sides = new HashSet<Vector3>();
            foreach (var skirt in skirts.Chunk(VerticesPerSkirt))
            {
                var middle = skirt.Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / VerticesPerSkirt - Cell - new Vector3(0.5f);
                var normal = Vector3Directions.CardinalDirections.MaxBy(d => Vector3.Dot(d, middle with { Y = 0f }));
                sides.Add(normal);
                Assert.All(skirt, v =>
                {
                    var local = v.Position - Cell;
                    var past = Vector3.Dot(local - new Vector3(0.5f), normal) - 0.5f;
                    // Hinged on the top edge, and below it only ever outside the block and inside what the culls allow
                    if (local.Y > 1f - 1e-4f) Assert.Equal(0f, past, 4);
                    else Assert.InRange(past, 1e-3f, ReflectionCull.MeshOverhangBlocks);
                    Assert.InRange(local.Y, 0f, 1f + 1e-4f);
                    Assert.Equal(type.BiomeTint != null, v.IsBiomeTinted);
                });
            }
            Assert.Equal(4, sides.Count);
        }
    }

    [Theory]
    [InlineData("stone")]
    [InlineData("glass")]
    [InlineData("oak_leaves")]
    [InlineData("grass")]
    public void AFullBlockAgainstASideLeavesItBare(string neighbor)
    {
        // Another turf block brings three open sides of its own
        Assert.Equal(neighbor == "grass" ? 6 : 3, SkirtsBeside(neighbor));
    }

    [Theory]
    [InlineData("tall_grass")]
    [InlineData("cobblestone_slab")]
    public void ABlockThatLeavesTheSideOpenKeepsTheSkirt(string neighbor) => Assert.Equal(4, SkirtsBeside(neighbor));

    [Theory]
    [InlineData(LeafStyle.Fast)]
    [InlineData(LeafStyle.Balanced)]
    [InlineData(LeafStyle.Fancy)]
    public void SkirtsHangExactlyInTheStylesThatGrowTheLeafFringe(int style)
    {
        var leaves = BlockType.Types.Values.First(t => t.HasFringe);
        LeafStyle.Current = style;
        foreach (var type in SkirtBlocks())
        foreach (var greedy in new[] { true, false })
            Assert.Equal(LeafFringe.Grows(leaves, 0), SkirtVertices(type, greedy, Cell).Count > 0);
    }

    [Fact]
    public void NoSkirtHangsInAFluid() => Assert.Equal(3, SkirtsBeside("water"));

    [Fact]
    public void AStairClosesOnlyTheSideItsBackStandsAgainst()
    {
        // Of the four ways a stair turns, one stands with its whole back to the turf
        var counts = Enumerable.Range(0, 4).Select(facing => SkirtsBeside("cobblestone_stairs", (byte)facing)).Order();
        Assert.Equal([3, 4, 4, 4], counts);
    }

    [Fact]
    public void ANeighborAcrossTheChunkBorderClosesTheSideToo()
    {
        var grass = ContentRegistry.RequireBlock("grass");
        foreach (var greedy in new[] { true, false })
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            center.SetBlockRaw(15, 8, 8, grass.Id, 0);
            manager.Chunks[MeshTestWorld.HighAbove + Vector3.UnitX].SetBlockRaw(0, 8, 8, ContentRegistry.RequireBlock("glass").Id, 0);
            var mesh = center.GenerateMeshData(manager, greedy);
            Assert.Equal(3 * VerticesPerSkirt, mesh!.Vertices.Count(v => v.Layer == grass.SkirtTile));
        }
    }

    [Fact]
    public void BothMeshPathsHangTheSameSkirts()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        foreach (var type in SkirtBlocks())
        {
            (Vector3, ushort, byte)[] others = [(new(9, 8, 8), type.Id, 0), (new(9, 9, 8), type.Id, 0), (new(8, 8, 9), stone, 0)];
            Assert.Equal(SkirtVertices(type, false, Cell, others).Select(Describe).Order(),
                SkirtVertices(type, true, Cell, others).Select(Describe).Order());
        }

        static string Describe(Vertex v) =>
            $"{v.Position} {v.PackedColor} {v.Uv} {v.Sun} {v.Block} {v.Normal} {v.WaterSurface} {v.LightTint}";
    }
}
