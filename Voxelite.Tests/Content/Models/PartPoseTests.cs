using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Content.Models;

/// <summary>
/// The moving parts of a model (<see cref="ModelPart"/>, <see cref="PartPose"/>): a part stands exactly as authored at
/// its rest point, so a still machine is its model; no curve ever jumps, across the end of the cycle either; a part is
/// set into its cell exactly as the chunk sets the rest of its block, in every facing and upright; a part the network
/// turns goes round the same way in the world whichever way its block faces; and only an element that names a part
/// leaves the chunk mesh.
/// </summary>
public sealed class PartPoseTests
{
    public PartPoseTests() => TestContent.EnsureLoaded();

    private static IEnumerable<BlockType> WithParts() =>
        BlockType.Types.Values.Where(t => t.BakedModel is { Parts.Length: > 0 });

    private static void AssertNear(Matrix4x4 expected, Matrix4x4 actual, string what)
    {
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 4; column++)
            Assert.True(MathF.Abs(expected[row, column] - actual[row, column]) < 1e-4f,
                $"{what}: [{row},{column}] is {actual[row, column]}, expected {expected[row, column]}");
    }

    [Fact]
    public void EveryPowerBlockAndMachineHasMovingParts()
    {
        var still = BlockType.Types.Values.Where(t => t.Power != null && t.BakedModel is { Parts.Length: 0 })
            .Select(t => t.Name);
        Assert.Empty(still);
    }

    [Fact]
    public void APartStandsAsAuthoredAtItsRestPoint()
    {
        Assert.NotEmpty(WithParts());
        foreach (var type in WithParts())
        foreach (var part in type.BakedModel!.Parts)
            AssertNear(Matrix4x4.Identity, PartPose.Local(part, 0f, part.Rest, Vector3.One), $"{type.Name}/{part.Name}");
    }

    [Theory]
    [InlineData(PartCurve.Crank)]
    [InlineData(PartCurve.Sine)]
    [InlineData(PartCurve.Hammer)]
    [InlineData(PartCurve.Stamp)]
    [InlineData(PartCurve.Puff)]
    [InlineData(PartCurve.Press)]
    public void ACurveNeverJumpsNotEvenAsItsCycleStartsOver(PartCurve curve)
    {
        const int samples = 4000;
        // No stroke is quicker than a twentieth of its cycle: a jump would show as a far steeper step
        const float steepest = 60f / samples;
        for (var i = 0; i <= samples + 10; i++)
        {
            var step = MathF.Abs(PartPose.Curve(curve, (i + 1f) / samples) - PartPose.Curve(curve, (float)i / samples));
            Assert.True(step < steepest, $"{curve} jumps by {step} at {(float)i / samples}");
        }
    }

    [Theory]
    [InlineData(PartCurve.Hammer)]
    [InlineData(PartCurve.Stamp)]
    public void AFallingToolIsDownAsItsCycleEndsAndComesDownFasterThanItWentUp(PartCurve curve)
    {
        const int samples = 2000;
        Assert.Equal(0f, PartPose.Curve(curve, 0f), 4);
        Assert.True(PartPose.Curve(curve, 1f - 1f / samples) < 0.05f, $"{curve} is not down as its cycle ends");

        var heights = Enumerable.Range(0, samples + 1).Select(i => PartPose.Curve(curve, (float)i / samples)).ToArray();
        var top = Array.IndexOf(heights, heights.Max());
        Assert.Equal(1f, heights[top], 3);
        // From the last moment at the top to the first back at rest, against the climb up to the top
        var lastTop = Array.FindLastIndex(heights, h => h > 0.999f);
        var landed = Array.FindIndex(heights, lastTop, h => h < 0.001f);
        var leftRest = Array.FindLastIndex(heights, top, h => h < 0.05f);
        Assert.True(landed >= 0, $"{curve} never lands");
        Assert.True(landed - lastTop < (top - leftRest) / 2, $"{curve} falls no faster than it rises");
    }

    [Fact]
    public void AStampMillsStampsFallOneAfterAnother()
    {
        var stamps = ContentRegistry.RequireBlock("stamp_mill").BakedModel!.Parts
            .Where(p => p.Curve == PartCurve.Stamp).ToList();
        Assert.True(stamps.Count > 1);
        // The moment each stamp lands, as a share of the mill's cycle
        var landings = stamps.Select(stamp =>
        {
            const int samples = 600;
            for (var i = 1; i <= samples; i++)
            {
                var before = PartPose.Curve(stamp.Curve, (i - 1f) / samples * stamp.Ratio + stamp.Offset);
                var now = PartPose.Curve(stamp.Curve, (float)i / samples * stamp.Ratio + stamp.Offset);
                if (before > 0f && now <= 0f) return (float)i / samples;
            }
            return -1f;
        }).OrderBy(t => t).ToList();
        Assert.DoesNotContain(-1f, landings);
        for (var i = 1; i < landings.Count; i++)
            Assert.True(landings[i] - landings[i - 1] > 0.5f / landings.Count, "two stamps land together");
    }

    [Fact]
    public void APartIsSetIntoItsCellExactlyAsTheChunkSetsTheRestOfItsBlock()
    {
        foreach (var type in WithParts())
        {
            Assert.NotNull(type.RotatedModels);
            var authored = type.BakedModel!.Quads;
            for (var shape = 0; shape < type.RotatedModels!.Length; shape++)
            {
                var placement = PartPose.Placement(type, shape);
                var turned = type.RotatedModels[shape].Quads;
                Assert.Equal(authored.Length, turned.Length);
                for (var q = 0; q < authored.Length; q++)
                {
                    var expected = turned[q].Positions.Aggregate(Vector3.Zero, (sum, p) => sum + p) / turned[q].Positions.Length;
                    var middle = authored[q].Positions.Aggregate(Vector3.Zero, (sum, p) => sum + p) / authored[q].Positions.Length;
                    var actual = Vector3.Transform(middle, placement);
                    Assert.True(Vector3.Distance(expected, actual) < 1e-4f,
                        $"{type.Name} shape {shape} quad {q}: {actual}, the chunk has it at {expected}");
                    var normal = Vector3.TransformNormal(authored[q].Normal, placement);
                    Assert.True(Vector3.Distance(turned[q].Normal, normal) < 1e-4f, $"{type.Name} shape {shape} quad {q} normal");
                }
            }
        }
    }

    [Fact]
    public void ANetworkedTurnGoesRoundTheSameWayInTheWorldWhicheverWayItsBlockFaces()
    {
        var shaft = ContentRegistry.RequireBlock("shaft");
        var rotor = Assert.Single(shaft.BakedModel!.Parts);
        const float turn = 0.7f;
        var center = new Vector3(0.5f);
        for (var shape = 0; shape < shaft.RotatedModels!.Length; shape++)
        {
            var placement = PartPose.Placement(shape, VolumeSize.Cube(1));
            var posed = PartPose.Local(rotor, turn, 0f, PartPose.Senses(placement)) * placement;
            // The same turn about the world axis the block lies along, whatever its facing
            var about = PowerNetworks.AxisOf((byte)shape) switch
            {
                0 => Matrix4x4.CreateRotationX(turn),
                1 => Matrix4x4.CreateRotationY(turn),
                _ => Matrix4x4.CreateRotationZ(turn),
            };
            var expected = placement * Matrix4x4.CreateTranslation(-center) * about * Matrix4x4.CreateTranslation(center);
            AssertNear(expected, posed, $"shape {shape}");
        }
    }

    [Fact]
    public void AStillNetworkAndAMachineAtRestMoveNothingAndAWorkingPartIgnoresTheNetwork()
    {
        foreach (var type in WithParts())
        foreach (var part in type.BakedModel!.Parts)
        {
            var atRest = PartPose.Local(part, 0f, part.Rest, Vector3.One);
            var turned = PartPose.Local(part, 2.3f, part.Rest, Vector3.One);
            var worked = PartPose.Local(part, 0f, part.Rest + 0.37f, Vector3.One);
            if (part.Drive != PartDrive.Network)
            {
                AssertNear(atRest, turned, $"{type.Name}/{part.Name} follows the network");
                Assert.NotEqual(atRest, worked);
            }
            else
            {
                AssertNear(atRest, worked, $"{type.Name}/{part.Name} follows the work cycle");
                Assert.NotEqual(atRest, turned);
            }
        }
    }

    [Fact]
    public void OnlyAnElementThatNamesAPartLeavesTheChunkMeshAndItsCellIsRecordedForThePartPass()
    {
        foreach (var type in WithParts())
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            center.SetBlockRaw(4, 4, 4, type.Id, 0);
            var mesh = center.GenerateMeshData(manager)!;
            Assert.Contains((ushort)Chunk.Idx(4, 4, 4), mesh.PartCells!);
            // A flooded block meshes the water in its cell besides, which is no part of its model
            if (FloodedBlocks.IsFlooded(type.Id)) continue;
            var standing = type.BakedModel!.Quads.Count(q => q.Part < 0);
            var drawn = (mesh.Vertices.Count + mesh.TranslucentVertices.Count) / 4;
            Assert.True(drawn <= standing, $"{type.Name}: {drawn} quads meshed, only {standing} stand still");
            Assert.Equal(standing == 0, drawn == 0);
        }

        var (bareManager, bare) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        bare.SetBlockRaw(4, 4, 4, ContentRegistry.RequireBlock("stone").Id, 0);
        Assert.Null(bare.GenerateMeshData(bareManager)!.PartCells);
    }

    [Fact]
    public void AModelThatNamesAnUnknownPartOrLeavesAStrokeWithoutTravelIsRefused()
    {
        static BlockModel Model(string part, ModelDefinition.PartDefinition definition) => new("test part",
            new Dictionary<string, string>(),
            [
                new ModelDefinition.ElementDefinition
                {
                    From = [0, 0, 0], To = [16, 16, 16], Part = part,
                    Faces = new() { ["north"] = new() { Texture = "oak_planks" } },
                },
            ])
        {
            Parts = new Dictionary<string, ModelDefinition.PartDefinition> { ["arm"] = definition },
        };

        Assert.Equal(0, Assert.Single(ModelBaker.Bake(Model("arm", new())).Quads).Part);
        Assert.Throws<InvalidOperationException>(() => ModelBaker.Bake(Model("leg", new())));
        Assert.Throws<InvalidOperationException>(() => ModelBaker.Bake(Model("arm", new() { Motion = "slide" })));
        Assert.Throws<InvalidOperationException>(() => ModelBaker.Bake(Model("arm", new() { Motion = "wobble" })));
    }
}
