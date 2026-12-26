using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// What grows out of a block's open faces (<c>FaceCluster</c>), the crystals of a gem and the rocks of an ore: every face
/// that looks into air or a fluid grows a cluster and no other face does, across chunk borders too; a cluster keeps to
/// the cell in front of its face, is the same after every remesh and differs from its neighbors'; and the greedy pass and
/// the per-voxel replay grow the very same ones. Rocks are low, wide and flat on top, and every ore has them.
/// </summary>
public sealed class FaceClusterTests
{
    private static readonly Vector3 Cell = new(8, 8, 8);

    public FaceClusterTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    private static BlockType[] ClusterBlocks()
    {
        var blocks = BlockType.Types.Values.Where(t => t.HasCluster).ToArray();
        Assert.NotEmpty(blocks);
        return blocks;
    }

    private static BlockType BlockWith(ClusterShape shape) => ClusterBlocks().First(t => t.Cluster == shape);

    private static ulong HashOf(ulong seed) => seed * 0x9E3779B97F4A7C15UL;

    private static void Place(Chunk chunk, Vector3 cell, ushort id, byte state = 0) =>
        chunk.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, id, state);

    private static List<Vertex[]> ClusterQuads(ChunkManager manager, Chunk center, BlockType type, bool greedy = true)
    {
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        return mesh.Vertices.Chunk(4).Where(q => q[0].Layer == type.ClusterTile).ToList();
    }

    // The cluster quads of the block at `cell` by the face they grow on: the one side of the cell they stick out of
    private static ILookup<int, string> ByFace(IEnumerable<Vertex[]> quads, Vector3 cell) =>
        quads.ToLookup(q => FaceOf(q, cell), q => string.Join(" | ", q.Select(Describe)));

    private static int FaceOf(Vertex[] quad, Vector3 cell)
    {
        var center = cell + new Vector3(0.5f);
        return Enumerable.Range(0, 6).MaxBy(f =>
            quad.Max(v => Vector3.Dot(v.Position - center, Chunk.CubeFaces[f].normal)));
    }

    private static string Describe(Vertex v) =>
        $"{v.Position} {v.PackedColor} {v.Uv} {v.Sun} {v.Block} {v.Normal} {v.LightTint} {v.WaterSurface}";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALoneBlockGrowsAClusterOnAllSixSidesInsideTheCellsInFrontOfThem(bool greedy)
    {
        foreach (var type in ClusterBlocks())
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            Place(center, Cell, type.Id);
            var quads = ClusterQuads(manager, center, type, greedy);
            Assert.Equal(6, ByFace(quads, Cell).Count);

            foreach (var quad in quads)
            {
                var normal = Chunk.CubeFaces[FaceOf(quad, Cell)].normal;
                foreach (var vertex in quad)
                {
                    var fromCenter = vertex.Position - Cell - new Vector3(0.5f);
                    var across = Vector3.Abs(fromCenter - normal * Vector3.Dot(fromCenter, normal));
                    // Within the face's footprint, so a wall beside the face is never pierced...
                    Assert.True(MathF.Max(across.X, MathF.Max(across.Y, across.Z)) <= 0.5f, $"{type.Name} at {fromCenter}");
                    // ...and short of the block across the cell in front, well inside what the culls allow for
                    var reach = Vector3.Dot(fromCenter, normal) - 0.5f;
                    Assert.True(reach < 1f && reach < ReflectionCull.MeshOverhangBlocks, $"{type.Name} reaches {reach}");
                }
            }
        }
    }

    [Theory]
    [InlineData(ClusterShape.Spikes, "stone")]
    [InlineData(ClusterShape.Spikes, "glass")]
    [InlineData(ClusterShape.Spikes, "torch")]
    [InlineData(ClusterShape.Spikes, "oak_leaves")]
    [InlineData(ClusterShape.Rocks, "stone")]
    [InlineData(ClusterShape.Rocks, "torch")]
    public void ABlockInFrontOfAFaceTakesItsClusterAndNoOthers(ClusterShape shape, string neighbor)
    {
        var type = BlockWith(shape);
        for (var covered = 0; covered < 6; covered++)
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            Place(center, Cell, type.Id);
            var open = ByFace(ClusterQuads(manager, center, type), Cell);

            var inFront = Cell + Chunk.CubeFaces[covered].normal;
            Place(center, inFront, Block(neighbor));
            var after = ByFace(ClusterQuads(manager, center, type), Cell);
            Assert.False(after.Contains(covered), $"{neighbor} leaves a cluster on face {covered}");
            for (var f = 0; f < 6; f++)
                if (f != covered)
                    Assert.Equal(open[f].Count(), after[f].Count());

            // Broken again, the face grows back exactly what it had
            Place(center, inFront, BlockType.Air);
            var again = ByFace(ClusterQuads(manager, center, type), Cell);
            Assert.Equal(open[covered], again[covered]);
        }
    }

    [Fact]
    public void OnlyAirAndFluidsLeaveRoomForACluster()
    {
        foreach (var type in ClusterBlocks())
        {
            Assert.True(FaceCluster.Grows(type, BlockType.Air));
            Assert.All(BlockType.Types.Values, other => Assert.Equal(other.Fluid, FaceCluster.Grows(type, other.Id)));
        }
        Assert.False(FaceCluster.Grows(ContentRegistry.RequireBlock("stone"), BlockType.Air));
    }

    [Theory]
    [InlineData(ClusterShape.Spikes)]
    [InlineData(ClusterShape.Rocks)]
    public void ABlockAcrossTheChunkBorderCoversTheFaceToo(ClusterShape shape)
    {
        const int east = 3; // +X in Chunk.CubeFaces order
        var type = BlockWith(shape);
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var next = manager.Chunks[MeshTestWorld.HighAbove + Vector3.UnitX];
        var atBorder = new Vector3(Chunk.Size - 1, 8, 8);
        Place(center, atBorder, type.Id);
        Assert.True(ByFace(ClusterQuads(manager, center, type), atBorder).Contains(east));

        Place(next, new Vector3(0, 8, 8), Block("stone"));
        Assert.False(ByFace(ClusterQuads(manager, center, type), atBorder).Contains(east));
    }

    [Theory]
    [InlineData(ClusterShape.Spikes)]
    [InlineData(ClusterShape.Rocks)]
    public void EveryFaceAndEveryCellGrowsItsOwnClusterOverAgain(ClusterShape shape)
    {
        var type = BlockWith(shape);
        var cells = new[] { Cell, Cell + new Vector3(3, 0, 0), Cell + new Vector3(0, 3, 0), Cell + new Vector3(0, 0, 3) };
        var shapes = new HashSet<string>();
        foreach (var cell in cells)
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            Place(center, cell, type.Id);
            var quads = ClusterQuads(manager, center, type);
            Assert.Equal(quads.SelectMany(q => q).Select(Describe),
                ClusterQuads(manager, center, type).SelectMany(q => q).Select(Describe));

            // How far each cluster's vertices stand off their face, which no turn of the face changes
            for (var f = 0; f < 6; f++)
            {
                var normal = Chunk.CubeFaces[f].normal;
                shapes.Add(string.Join(" ", quads.Where(q => FaceOf(q, cell) == f).SelectMany(q => q)
                    .Select(v => MathF.Round(Vector3.Dot(v.Position - cell - new Vector3(0.5f), normal), 3))));
            }
        }
        Assert.Equal(cells.Length * 6, shapes.Count);
    }

    [Fact]
    public void BothMeshPathsGrowTheSameClusters()
    {
        foreach (var type in ClusterBlocks())
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            foreach (var cell in new[] { Cell, new(9, 8, 8), new(9, 9, 8), new(4, 3, 12), new(0, 15, 0) })
                Place(center, cell, type.Id);
            // A corner of stone and a lamp for the occlusion and the light, and a face under water
            Place(center, new Vector3(8, 9, 9), Block("stone"));
            Place(center, new Vector3(6, 9, 8), Block("lamp"));
            Place(center, new Vector3(4, 4, 12), Block("water"), FluidState.Source);

            var greedy = ClusterQuads(manager, center, type, greedy: true).SelectMany(q => q).Select(Describe).Order().ToList();
            var scalar = ClusterQuads(manager, center, type, greedy: false).SelectMany(q => q).Select(Describe).Order().ToList();
            Assert.Equal(scalar, greedy);
        }
    }

    [Theory]
    [InlineData(ClusterShape.Spikes)]
    [InlineData(ClusterShape.Rocks)]
    public void AClusterUnderWaterKeepsTheWaterSurfaceAndADryOneItsExactNormal(ClusterShape shape)
    {
        const int top = 4; // +Y in Chunk.CubeFaces order
        var type = BlockWith(shape);
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        Place(center, Cell, type.Id);
        Place(center, Cell + Vector3.UnitY, Block("water"), FluidState.Source);
        var mesh = center.GenerateMeshData(manager, greedy: true)!;
        var surface = mesh.Vertices.First(v => v.Layer == type.FaceTiles[top] && v.IsSubmerged).WaterSurface;

        foreach (var quad in ClusterQuads(manager, center, type))
        {
            var wet = FaceOf(quad, Cell) == top;
            Assert.All(quad, v => Assert.Equal(wet, v.IsSubmerged));
            if (wet) Assert.All(quad, v => Assert.Equal(surface, v.WaterSurface));
        }
    }

    [Theory]
    [InlineData(ClusterShape.Spikes)]
    [InlineData(ClusterShape.Rocks)]
    public void EveryFacetIsFlatAndTurnedOutward(ClusterShape shape)
    {
        Span<ClusterPiece> pieces = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        for (var seed = 1UL; seed <= 200; seed++)
        {
            var count = ClusterGrowth.Grow(shape, HashOf(seed), pieces);
            foreach (var piece in pieces[..count])
            for (var facet = 0; facet < piece.FacetCount; facet++)
            {
                var normal = piece.Facet(facet, corners, uvs);
                Assert.Equal(1f, normal.Length(), 3);
                Assert.Equal(0f, Vector3.Dot(corners[2] - corners[0], normal), 3);
                Assert.Equal(0f, Vector3.Dot(corners[3] - corners[0], normal), 3);
                // Away from the inside of the piece, and wound that way too
                var inside = new Vector3(piece.Root, 0f) + piece.Axis * (piece.Length * 0.25f);
                Assert.True(Vector3.Dot((corners[0] + corners[1]) * 0.5f - inside, normal) > 0f);
                Assert.True(Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), normal) > 0f);
                // The texture keeps the blocks' scale across the facet
                var stretch = Vector3.Distance(corners[0], corners[1]) - Vector2.Distance(uvs[0], uvs[1]);
                Assert.True(MathF.Abs(stretch) < 0.005f, $"facet {facet} is off its tile's scale by {stretch}");
            }
        }
    }

    [Theory]
    [InlineData(ClusterShape.Spikes)]
    [InlineData(ClusterShape.Rocks)]
    public void AFacetReadsOnlyItsOwnPartOfTheTile(ClusterShape shape)
    {
        Span<ClusterPiece> pieces = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        for (var seed = 1UL; seed <= 200; seed++)
        {
            var count = ClusterGrowth.Grow(shape, HashOf(seed), pieces);
            foreach (var piece in pieces[..count])
            for (var facet = 0; facet < piece.FacetCount; facet++)
            {
                piece.Facet(facet, corners, uvs);
                // A flat top has a quarter of the tile, a side one of the four strips: whole for a spike, half for a rock
                var top = piece.IsTop(facet);
                var halfWidth = (top ? 0.25f : 0.125f) + 1e-4f;
                var (first, last) = top ? (-0.25f, 0.25f) : (0f, piece.HasFlatTop ? 0.5f : 1f);
                foreach (var uv in uvs)
                {
                    Assert.InRange(uv.X, -halfWidth, halfWidth);
                    Assert.InRange(uv.Y, first, last);
                }
            }
        }
    }

    [Fact]
    public void RocksAreLowWideAndFlatOnTopAndNoTwoOfAFaceAreAlike()
    {
        Span<ClusterPiece> rocks = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        for (var seed = 1UL; seed <= 200; seed++)
        {
            var count = ClusterGrowth.Grow(ClusterShape.Rocks, HashOf(seed), rocks);
            Assert.True(count > 1);
            for (var i = 0; i < count; i++)
            {
                var rock = rocks[i];
                Assert.True(rock.Radius * 2f > rock.Length, $"a rock {rock.Radius * 2f} wide stands {rock.Length} out");
                if (i > 0) Assert.True(rock.Radius < rocks[i - 1].Radius && rock.Length < rocks[i - 1].Length);

                var tops = 0;
                for (var facet = 0; facet < rock.FacetCount; facet++)
                {
                    var normal = rock.Facet(facet, corners, uvs);
                    if (rock.IsTop(facet))
                    {
                        tops++;
                        // Hardly tilted off the face it lies in
                        Assert.True(normal.Z > 0.95f, $"a flat top faces {normal}");
                        continue;
                    }
                    // Sunk into the block all around, so no gap shows under a tilted rock
                    Assert.True(corners[0].Z < 0f && corners[1].Z < 0f);
                }
                Assert.True(tops > 0);
            }
        }
    }

    [Fact]
    public void RocksCostLessThanCrystals()
    {
        Assert.True(Facets(ClusterShape.Rocks) < Facets(ClusterShape.Spikes));

        static int Facets(ClusterShape shape)
        {
            Span<ClusterPiece> pieces = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
            var facets = 0;
            for (var seed = 1UL; seed <= 200; seed++)
            {
                var count = ClusterGrowth.Grow(shape, HashOf(seed), pieces);
                foreach (var piece in pieces[..count]) facets += piece.FacetCount;
            }
            return facets;
        }
    }

    [Fact]
    public void EveryOreGrowsAClusterAndOnlyOresGrowRocks()
    {
        var ores = BlockType.Types.Values.Where(t => ContentRegistry.IsInTag("ore", t.Id)).ToList();
        Assert.NotEmpty(ores);
        Assert.All(ores, ore => Assert.True(ore.HasCluster, $"{ore.Name} is an ore with flat faces"));
        Assert.All(ClusterBlocks().Where(t => t.Cluster == ClusterShape.Rocks), type => Assert.Contains(type, ores));
        // What only holds or works ore, and the rock around it
        foreach (var name in new[] { "stone", "basalt", "ore_crate_coal", "ore_washer" })
            Assert.False(ContentRegistry.RequireBlock(name).HasCluster, $"{name} is no ore");
    }

    [Fact]
    public void AClusterShinesAndGlowsAsItsBlockDoes()
    {
        foreach (var type in ClusterBlocks())
            Assert.Equal(TileMaterials.Of(type.FaceTiles[0]), TileMaterials.Of(type.ClusterTile));
    }

    [Fact]
    public void TheItemCarriesClustersOnAllSixSides()
    {
        foreach (var type in ClusterBlocks())
        {
            var cluster = BlockCubeCache.WholeModel(type).Quads.Where(q => q.Tile == type.ClusterTile).ToList();
            foreach (var (normal, _) in Chunk.CubeFaces)
                Assert.Contains(cluster, q => q.Positions.Any(p => Vector3.Dot(p - new Vector3(0.5f), normal) > 0.5f));

            // What breaks off the block is its bare cube
            var chip = BlockCubeCache.BuildTintedCube(type);
            Assert.DoesNotContain(chip.Vertices, v => v.Layer == type.ClusterTile);
        }
    }
}
