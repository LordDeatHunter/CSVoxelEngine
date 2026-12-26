using System;
using System.Text.Json;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The <c>stageNames</c> block field: a name for every stage or a refusal that names the file, the name of a cell follows its
/// state byte, and a block without them keeps its one name in every state.
/// </summary>
public sealed class StageNameTests
{
    private const string Path = "assets/data/blocks/odd.json";

    public StageNameTests() => TestContent.EnsureLoaded();

    private static BlockDefinition Named(params string[] names)
    {
        var model = JsonDocument.Parse("\"block/cube_all\"").RootElement;
        return new BlockDefinition { Stages = [model, model], StageNames = names };
    }

    [Fact]
    public void EveryStageNeedsItsName()
    {
        Assert.Null(StageFieldRules.ParseStageNames(new BlockDefinition(), 0, Path));
        Assert.Equal(["Dry", "Green"], StageFieldRules.ParseStageNames(Named("Dry", "Green"), 2, Path));
        foreach (var (definition, stages) in new[] { (Named("Dry"), 2), (Named("Dry", " "), 2), (Named("Dry", "Green"), 0) })
        {
            var error = Assert.Throws<InvalidOperationException>(() => StageFieldRules.ParseStageNames(definition, stages, Path));
            Assert.Contains(Path, error.Message);
        }
    }

    [Fact]
    public void ABlockIsCalledByTheStageItsCellIsIn()
    {
        foreach (var type in BlockType.ById)
        {
            if (type == null) continue;
            if (type.StageNames is not { } names)
            {
                Assert.Equal(type.DisplayName, type.DisplayNameFor(byte.MaxValue));
                continue;
            }
            for (byte stage = 0; stage < names.Length; stage++) Assert.Equal(names[stage], type.DisplayNameFor(stage));
            Assert.Equal(names[^1], type.DisplayNameFor(byte.MaxValue));
        }
    }
}
