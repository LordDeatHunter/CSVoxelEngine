using System;
using System.Linq;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Data;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// Translucent solids in the blended mesh (ice, glass): a <c>oneSided</c> block's quads carry the one-sided flag
/// the world fragment discards back faces by while a plain translucent block's do not, a fluid under a translucent
/// lid draws before the lid inside the chunk (the pass writes depth and sorts only whole chunks), only a translucent
/// non-fluid block may be one-sided, and a snow layer over see-through ground keeps its bottom face.
/// </summary>
public sealed class TranslucentSolidMeshTests
{
    public TranslucentSolidMeshTests() => TestContent.EnsureLoaded();

    private static BlockType GreedyTranslucent(bool oneSided) =>
        BlockType.ById.First(t => t is { Translucent: true, Fluid: false } && t.OneSided == oneSided
                                  && BlockType.IsGreedy(t.Id))!;

    private static ChunkMeshData MeshOf(Action<Chunk> fill)
    {
        var (manager, chunk) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        fill(chunk);
        return chunk.GenerateMeshData(manager)!;
    }

    private static byte Alpha(Vertex v) => (byte)(v.PackedColor >> 24);

    [Fact]
    public void OnlyAOneSidedBlocksQuadsCarryTheOneSidedFlag()
    {
        foreach (var oneSided in new[] { true, false })
        {
            var type = GreedyTranslucent(oneSided);
            var mesh = MeshOf(c => c.SetBlockRaw(5, 5, 5, type.Id, 0));

            Assert.NotEmpty(mesh.TranslucentVertices);
            Assert.All(mesh.TranslucentVertices,
                v => Assert.Equal(oneSided, Alpha(v) == Vertex.OneSidedAlpha));
        }
    }

    [Fact]
    public void AFluidUnderATranslucentLidDrawsBeforeTheLid()
    {
        var lid = GreedyTranslucent(oneSided: true);
        var water = ContentRegistry.RequireBlock("water").Id;
        var mesh = MeshOf(c =>
        {
            for (var x = 4; x < 8; x++)
            for (var z = 4; z < 8; z++)
            {
                c.SetBlockRaw(x, 4, z, water, 0);
                c.SetBlockRaw(x, 5, z, lid.Id, 0);
            }
        });

        var isFluid = mesh.TranslucentIndices.Select(i => Alpha(mesh.TranslucentVertices[(int)i]) == 254).ToArray();
        Assert.Contains(true, isFluid);
        Assert.Contains(false, isFluid);
        var firstLid = Array.IndexOf(isFluid, false);
        Assert.DoesNotContain(true, isFluid[firstLid..]);
    }

    [Fact]
    public void MovingTheGreedyQuadsBehindKeepsEveryQuadAndItsWinding()
    {
        var indices = new System.Collections.Generic.List<uint> { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10 };
        ChunkMeshBuilder.DrawGreedyBlendedLast(indices, 6);
        Assert.Equal(new uint[] { 4, 5, 6, 4, 6, 7, 8, 9, 10, 0, 1, 2, 0, 2, 3 }, indices);
    }

    [Fact]
    public void OnlyATranslucentSolidMayBeOneSided()
    {
        const string path = "data/blocks/x.json";
        BlockFieldRules.ValidateOneSided(new BlockDefinition { OneSided = true, Translucent = true }, path);
        BlockFieldRules.ValidateOneSided(new BlockDefinition(), path);

        foreach (var definition in new[]
                 {
                     new BlockDefinition { OneSided = true },
                     new BlockDefinition { OneSided = true, Translucent = true, Fluid = true },
                 })
            Assert.Contains(path, Assert.Throws<InvalidOperationException>(
                () => BlockFieldRules.ValidateOneSided(definition, path)).Message);
    }

    [Fact]
    public void AThinSnowLayerOverSeeThroughGroundKeepsItsBottom()
    {
        var snow = ContentRegistry.RequireBlock("snow").Id;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var clear = GreedyTranslucent(oneSided: true).Id;

        // Down-facing quads in the snow cell's floor plane (the ground's own bottom lies a cell lower)
        int SnowBottoms(ushort ground) => MeshOf(c =>
        {
            c.SetBlockRaw(5, 4, 5, ground, 0);
            c.SetBlockRaw(5, 5, 5, snow, 4);
        }).Vertices.Count(v => (v.Normal & 7) == 5 && MathF.Abs(((v.Position.Y % 16) + 16) % 16 - 5) < 1e-3f) / 4;

        Assert.Equal(0, SnowBottoms(stone));
        Assert.Equal(1, SnowBottoms(clear));
    }
}
