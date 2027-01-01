using System;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Logics;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>Rules of <see cref="TreeSpeciesCompiler.Compile"/>.</summary>
public sealed class TreeSpeciesCompilerTests
{
    private const string FakePath = "data/trees/x.json";

    private readonly ushort _woodId;
    private readonly ushort _leafId;
    private readonly ushort _waterId;

    public TreeSpeciesCompilerTests()
    {
        TestContent.EnsureLoaded();
        _woodId = ContentRegistry.RequireBlock("oak_log").Id;
        _leafId = ContentRegistry.RequireBlock("oak_leaves").Id;
        _waterId = ContentRegistry.RequireBlock("water").Id;
    }

    private ushort? Resolve(string n) => n switch
    {
        "block/wood" => _woodId,
        "block/leaf" => _leafId,
        "block/water" => _waterId,
        _ => null,
    };

    private static TreeSpeciesDefinition Valid() => new()
    {
        Wood = "block/wood",
        Leaves = "block/leaf",
        Growth = new()
        {
            Logic = GrowthLogicRegistry.ByName.Keys.First(),
            SignalEnergy = 10,
            UpProbability = 2,
            LowestBranchHeight = 3,
            MaturitySteps = [20, 40],
        },
        Thickness = new() { TipPx = 1, PipeExponent = 2f, MaxPx = 16 },
        LeafCluster = new() { Radius = 2, Hydration = 3, TipMaxPx = 3 },
        Features = [new() { Type = "roots", Depth = 3 }],
    };

    [Fact]
    public void EveryRejectionNamesTheFile()
    {
        // A different path must show up in the message, not a hardcoded one.
        const string other = "elsewhere/trees/y.json";
        var dto = Valid();
        dto.Wood = "block/unknown";
        var e = Assert.Throws<InvalidOperationException>(
            () => TreeSpeciesCompiler.Compile("y", dto, other, Resolve));
        Assert.Contains(other, e.Message);
        Assert.DoesNotContain(FakePath, e.Message);
    }
}
