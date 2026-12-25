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
/// The crystals on a crystal block (<c>CrystalCluster</c>): every face that looks into air or a fluid grows a cluster
/// and no other face does, across chunk borders too; a cluster keeps to the cell in front of its face, is the same after
/// every remesh and differs from its neighbors'; and the greedy pass and the per-voxel replay grow the very same ones.
/// </summary>
public sealed class CrystalClusterTests
{
    private static readonly Vector3 Cell = new(8, 8, 8);

    public CrystalClusterTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    private static BlockType[] CrystalBlocks()
    {
        var blocks = BlockType.Types.Values.Where(t => t.HasCrystals).ToArray();
        Assert.NotEmpty(blocks);
        return blocks;
    }

    private static void Place(Chunk chunk, Vector3 cell, ushort id, byte state = 0) =>
        chunk.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, id, state);

    private static List<Vertex[]> CrystalQuads(ChunkManager manager, Chunk center, BlockType type, bool greedy = true)
    {
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        return mesh.Vertices.Chunk(4).Where(q => q[0].Layer == type.CrystalTile).ToList();
    }

    // The crystal quads of the block at `cell` by the face they grow on: the one side of the cell they stick out of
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
    public void ALoneBlockGrowsCrystalsOnAllSixSidesInsideTheCellsInFrontOfThem(bool greedy)
    {
        foreach (var type in CrystalBlocks())
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            Place(center, Cell, type.Id);
            var quads = CrystalQuads(manager, center, type, greedy);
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
    [InlineData("stone")]
    [InlineData("glass")]
    [InlineData("torch")]
    [InlineData("oak_leaves")]
    public void ABlockInFrontOfAFaceTakesItsCrystalsAndNoOthers(string neighbor)
    {
        var type = CrystalBlocks()[0];
        for (var covered = 0; covered < 6; covered++)
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            Place(center, Cell, type.Id);
            var open = ByFace(CrystalQuads(manager, center, type), Cell);

            var inFront = Cell + Chunk.CubeFaces[covered].normal;
            Place(center, inFront, Block(neighbor));
            var after = ByFace(CrystalQuads(manager, center, type), Cell);
            Assert.False(after.Contains(covered), $"{neighbor} leaves crystals on face {covered}");
            for (var f = 0; f < 6; f++)
                if (f != covered)
                    Assert.Equal(open[f].Count(), after[f].Count());

            // Broken again, the face grows back exactly what it had
            Place(center, inFront, BlockType.Air);
            var again = ByFace(CrystalQuads(manager, center, type), Cell);
            Assert.Equal(open[covered], again[covered]);
        }
    }

    [Fact]
    public void OnlyAirAndFluidsLeaveRoomForCrystals()
    {
        foreach (var type in CrystalBlocks())
        {
            Assert.True(CrystalCluster.Grows(type, BlockType.Air));
            Assert.All(BlockType.Types.Values, other => Assert.Equal(other.Fluid, CrystalCluster.Grows(type, other.Id)));
        }
        Assert.False(CrystalCluster.Grows(ContentRegistry.RequireBlock("stone"), BlockType.Air));
    }

    [Fact]
    public void ABlockAcrossTheChunkBorderCoversTheFaceToo()
    {
        const int east = 3; // +X in Chunk.CubeFaces order
        var type = CrystalBlocks()[0];
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var next = manager.Chunks[MeshTestWorld.HighAbove + Vector3.UnitX];
        var atBorder = new Vector3(Chunk.Size - 1, 8, 8);
        Place(center, atBorder, type.Id);
        Assert.True(ByFace(CrystalQuads(manager, center, type), atBorder).Contains(east));

        Place(next, new Vector3(0, 8, 8), Block("stone"));
        Assert.False(ByFace(CrystalQuads(manager, center, type), atBorder).Contains(east));
    }

    [Fact]
    public void EveryFaceAndEveryCellGrowsItsOwnClusterOverAgain()
    {
        var type = CrystalBlocks()[0];
        var cells = new[] { Cell, Cell + new Vector3(3, 0, 0), Cell + new Vector3(0, 3, 0), Cell + new Vector3(0, 0, 3) };
        var shapes = new HashSet<string>();
        foreach (var cell in cells)
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            Place(center, cell, type.Id);
            var quads = CrystalQuads(manager, center, type);
            Assert.Equal(quads.SelectMany(q => q).Select(Describe),
                CrystalQuads(manager, center, type).SelectMany(q => q).Select(Describe));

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
    public void BothMeshPathsGrowTheSameCrystals()
    {
        foreach (var type in CrystalBlocks())
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            foreach (var cell in new[] { Cell, new(9, 8, 8), new(9, 9, 8), new(4, 3, 12), new(0, 15, 0) })
                Place(center, cell, type.Id);
            // A corner of stone and a lamp for the occlusion and the light, and a face under water
            Place(center, new Vector3(8, 9, 9), Block("stone"));
            Place(center, new Vector3(6, 9, 8), Block("lamp"));
            Place(center, new Vector3(4, 4, 12), Block("water"), FluidState.Source);

            var greedy = CrystalQuads(manager, center, type, greedy: true).SelectMany(q => q).Select(Describe).Order().ToList();
            var scalar = CrystalQuads(manager, center, type, greedy: false).SelectMany(q => q).Select(Describe).Order().ToList();
            Assert.Equal(scalar, greedy);
        }
    }

    [Fact]
    public void ACrystalUnderWaterKeepsTheWaterSurfaceAndADryOneItsExactNormal()
    {
        const int top = 4; // +Y in Chunk.CubeFaces order
        var type = CrystalBlocks()[0];
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        Place(center, Cell, type.Id);
        Place(center, Cell + Vector3.UnitY, Block("water"), FluidState.Source);
        var mesh = center.GenerateMeshData(manager, greedy: true)!;
        var surface = mesh.Vertices.First(v => v.Layer == type.FaceTiles[top] && v.IsSubmerged).WaterSurface;

        foreach (var quad in CrystalQuads(manager, center, type))
        {
            var wet = FaceOf(quad, Cell) == top;
            Assert.All(quad, v => Assert.Equal(wet, v.IsSubmerged));
            if (wet) Assert.All(quad, v => Assert.Equal(surface, v.WaterSurface));
        }
    }

    [Fact]
    public void EveryFacetIsFlatAndTurnedOutward()
    {
        Span<CrystalSpike> spikes = stackalloc CrystalSpike[CrystalCluster.SpikesMax];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        for (var seed = 1UL; seed <= 200; seed++)
        {
            var count = CrystalCluster.Grow(seed * 0x9E3779B97F4A7C15UL, spikes);
            foreach (var spike in spikes[..count])
            for (var facet = 0; facet < spike.FacetCount; facet++)
            {
                var normal = spike.Facet(facet, corners, uvs);
                Assert.Equal(1f, normal.Length(), 3);
                Assert.Equal(0f, Vector3.Dot(corners[3] - corners[0], normal), 3);
                // Away from the axis, which every facet surrounds
                var middle = (corners[0] + corners[1]) * 0.5f;
                var fromRoot = middle - new Vector3(spike.Root, 0f);
                Assert.True(Vector3.Dot(fromRoot - spike.Axis * Vector3.Dot(fromRoot, spike.Axis), normal) > 0f);
                // The texture keeps the blocks' scale across the facet
                Assert.Equal(Vector3.Distance(corners[0], corners[1]), uvs[1].X - uvs[0].X, 3);
            }
        }
    }

    [Fact]
    public void TheCrystalsShineAndGlowAsTheirBlockDoes()
    {
        foreach (var type in CrystalBlocks())
            Assert.Equal(TileMaterials.Of(type.FaceTiles[0]), TileMaterials.Of(type.CrystalTile));
    }

    [Fact]
    public void TheItemCarriesCrystalsOnAllSixSides()
    {
        foreach (var type in CrystalBlocks())
        {
            var crystals = BlockCubeCache.WholeModel(type).Quads.Where(q => q.Tile == type.CrystalTile).ToList();
            foreach (var (normal, _) in Chunk.CubeFaces)
                Assert.Contains(crystals, q => q.Positions.Any(p => Vector3.Dot(p - new Vector3(0.5f), normal) > 0.5f));

            // What breaks off the block is its bare cube
            var chip = BlockCubeCache.BuildTintedCube(type);
            Assert.DoesNotContain(chip.Vertices, v => v.Layer == type.CrystalTile);
        }
    }
}
