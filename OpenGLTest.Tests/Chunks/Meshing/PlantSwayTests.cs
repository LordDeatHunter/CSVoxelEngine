using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// Rooted plants keep their roots: a swaying block whose model is not a full cube (tall grass,
/// a shrub, a flower) carries a per-vertex sway weight that eases from nothing at the model's
/// own base to full at its own top (from its top down for a plant hanging from the cell above), while a swaying full
/// cube (canopy leaves) keeps the uniform full sway it always had. The weight rides the vertex alpha of a swaying vertex
/// (<see cref="Vertex.SwayWeight"/>).
/// </summary>
public sealed class PlantSwayTests
{
    public PlantSwayTests() => TestContent.EnsureLoaded();

    private static IEnumerable<BlockType> SwayingBlocks(bool rooted) =>
        BlockType.Types.Values.Where(t => t.Sway && t.Renderer == BlockRenderer.Model
                                          && t.BakedModel is { } m && m.IsFullCube != rooted);

    // A rooted plant held by a rooted plant (the tall fern's top on its base): the pair sways as one stem
    private static BlockType? SwayingHolder(BlockType top) =>
        top is { SwaysFromRoot: true, SupportBlockId: not 0 } && BlockType.ById[top.SupportBlockId] is { SwaysFromRoot: true } holder
            ? holder
            : null;

    private static bool IsStackHalf(BlockType type) =>
        SwayingHolder(type) != null || BlockType.Types.Values.Any(t => SwayingHolder(t) == type);

    private static List<Vertex> MeshSingle(BlockType type, bool greedy) => MeshColumn(greedy, type);

    private static List<Vertex> MeshColumn(bool greedy, params BlockType[] bottomUp)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        for (var i = 0; i < bottomUp.Length; i++)
            center.SetBlockRaw(8, 8 + i, 8, bottomUp[i].Id, 0);
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        var vertices = mesh.Vertices.Concat(mesh.TranslucentVertices).ToList();
        Assert.NotEmpty(vertices);
        return vertices;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARootedPlantSwaysFromNothingAtItsRootToFullAtItsFreeEnd(bool greedy)
    {
        var plants = SwayingBlocks(rooted: true).Where(p => !IsStackHalf(p)).ToList();
        Assert.NotEmpty(plants);
        foreach (var plant in plants)
        {
            Assert.True(plant.SwaysFromRoot, $"{plant.Name} is a swaying sub-cell model but not rooted");
            var vertices = MeshSingle(plant, greedy);
            Assert.All(vertices, v => Assert.True(v.IsSwaying, $"{plant.Name} vertex at {v.Position} lost its sway"));

            var baseY = vertices.Min(v => v.Position.Y);
            var tipY = vertices.Max(v => v.Position.Y);
            Assert.True(tipY > baseY, $"{plant.Name} has no height to sway over");
            // A plant hanging from the cell above holds on at its top and swings at its lower end
            var (rootY, freeY) = plant.SupportAbove ? (tipY, baseY) : (baseY, tipY);
            Assert.All(vertices.Where(v => v.Position.Y == rootY),
                v => Assert.Equal(0f, v.SwayWeight));
            Assert.All(vertices.Where(v => v.Position.Y == freeY),
                v => Assert.Equal(1f, v.SwayWeight));

            // Never less sway farther from the root
            var outward = vertices.OrderBy(v => MathF.Abs(v.Position.Y - rootY)).ToList();
            for (var i = 1; i < outward.Count; i++)
                Assert.True(outward[i].SwayWeight >= outward[i - 1].SwayWeight,
                    $"{plant.Name}: weight drops between y {outward[i - 1].Position.Y} and {outward[i].Position.Y}");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATwoCellPlantBendsAsOneStemFromItsLowerRootToItsUpperTip(bool greedy)
    {
        var tops = BlockType.Types.Values.Where(t => SwayingHolder(t) != null).ToList();
        Assert.NotEmpty(tops);
        foreach (var top in tops)
        {
            var holder = SwayingHolder(top)!;
            var vertices = MeshColumn(greedy, holder, top);
            Assert.All(vertices, v => Assert.True(v.IsSwaying, $"{holder.Name}/{top.Name} vertex at {v.Position} lost its sway"));

            var byHeight = vertices.GroupBy(v => v.Position.Y).OrderBy(g => g.Key).ToList();
            // Every vertex at one height moves alike, so the seam between the halves never opens
            foreach (var level in byHeight)
                Assert.Single(level.Select(v => v.SwayWeight).Distinct());
            Assert.Equal(0f, byHeight[0].First().SwayWeight);
            Assert.Equal(1f, byHeight[^1].First().SwayWeight);
            for (var i = 1; i < byHeight.Count; i++)
                Assert.True(byHeight[i].First().SwayWeight >= byHeight[i - 1].First().SwayWeight,
                    $"{top.Name}: weight drops between y {byHeight[i - 1].Key} and {byHeight[i].Key}");

            // The lower half moves too, and its seam weight sits strictly between root and tip
            var seam = byHeight.Select(g => g.First().SwayWeight).Where(w => w > 0f && w < 1f);
            Assert.NotEmpty(seam);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CanopyCubesKeepTheirUniformFullSway(bool greedy)
    {
        var canopy = SwayingBlocks(rooted: false).ToList();
        Assert.NotEmpty(canopy);
        foreach (var leaves in canopy)
        {
            Assert.False(leaves.SwaysFromRoot, $"{leaves.Name} is a full cube and must not be rooted");
            Assert.All(MeshSingle(leaves, greedy), v =>
            {
                Assert.True(v.IsSwaying, $"{leaves.Name} vertex at {v.Position} lost its sway");
                Assert.Equal(1f, v.SwayWeight);
            });
        }
    }

    [Fact]
    public void ABlockThatDoesNotSwayCarriesNoWeight()
    {
        var stone = ContentRegistry.RequireBlock("stone");
        Assert.All(MeshSingle(stone, greedy: false), v => Assert.Equal(0f, v.SwayWeight));
    }

    [Fact]
    public void TheRootedHalfOfAPlantBarelyMoves()
    {
        foreach (var plant in SwayingBlocks(rooted: true))
        {
            var mid = (plant.SwayBaseY + plant.SwayTopY) * 0.5f;
            // Eased, not linear: below half sway at half height, and rising all the way to the free end
            Assert.True(plant.SwayWeightAt(mid) < 0.5f, $"{plant.Name} sways linearly");
            var previous = -1f;
            for (var i = 0; i <= 32; i++)
            {
                var fromRoot = (plant.SwayTopY - plant.SwayBaseY) * i / 32f;
                var w = plant.SwayWeightAt(plant.SupportAbove ? plant.SwayTopY - fromRoot : plant.SwayBaseY + fromRoot);
                Assert.True(w >= previous, $"{plant.Name}: weight drops at step {i}");
                previous = w;
            }
        }
    }

    [Fact]
    public void ASwayWeightNeverWearsTheFluidOrLodFoliageAlpha()
    {
        var previous = -1;
        for (var i = 0; i <= 10000; i++)
        {
            var a = Vertex.EncodeSwayWeight(i / 10000f);
            Assert.NotEqual(254, a);
            Assert.NotEqual(253, a);
            Assert.NotEqual(Vertex.OneSidedAlpha, a);
            Assert.True(a >= previous, $"encoding drops at weight {i / 10000f}");
            previous = a;
        }

        Assert.Equal(0, Vertex.EncodeSwayWeight(0f));
        Assert.Equal(255, Vertex.EncodeSwayWeight(1f));
    }
}
