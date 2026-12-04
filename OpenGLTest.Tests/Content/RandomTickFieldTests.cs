using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The <c>randomTick</c> block field at load: an unknown behavior is refused, a behavior that acts on other
/// blocks must name both of them and one that does not must name neither, and only a hanging block grows
/// down; the shipped random-ticking blocks link to registered blocks the way their behavior reads them.
/// </summary>
public sealed class RandomTickFieldTests
{
    public RandomTickFieldTests() => TestContent.EnsureLoaded();

    private static BlockDefinition Ticking(string behavior, string? target = null, string? becomes = null) =>
        new() { RandomTick = new BlockDefinition.RandomTickDefinition { Behavior = behavior, Target = target, Becomes = becomes } };

    public static TheoryData<string, string?, string?, bool> Illegal => new()
    {
        { "wither", "dirt", "dirt", true },
        { "grassSpread", "dirt", null, true },
        { "soak", null, "mud", true },
        { "growDown", "dirt", null, true },
        { "growDown", null, null, false },
    };

    [Theory]
    [MemberData(nameof(Illegal))]
    public void AMalformedRandomTickIsRefusedNamingTheFile(string behavior, string? target, string? becomes, bool hangs)
    {
        const string path = "assets/data/blocks/odd.json";
        var error = Assert.Throws<InvalidOperationException>(() =>
            BlockFieldRules.ParseRandomTick(Ticking(behavior, target, becomes), supportAbove: hangs, path));
        Assert.Contains(path, error.Message);
    }

    [Fact]
    public void AWellFormedRandomTickParsesToItsBehavior()
    {
        Assert.Equal(RandomTickKind.None, BlockFieldRules.ParseRandomTick(new BlockDefinition(), false, "plain.json"));
        Assert.Equal(RandomTickKind.GrassSpread,
            BlockFieldRules.ParseRandomTick(Ticking("grassSpread", "dirt", "dirt"), false, "turf.json"));
        Assert.Equal(RandomTickKind.Soak, BlockFieldRules.ParseRandomTick(Ticking("soak", "water", "mud"), false, "soil.json"));
        Assert.Equal(RandomTickKind.GrowDown, BlockFieldRules.ParseRandomTick(Ticking("growDown"), true, "vine.json"));
    }

    [Fact]
    public void EveryShippedRandomTickLinksTheBlocksItsBehaviorReads()
    {
        var ticking = 0;
        foreach (var type in BlockType.Types.Values)
        {
            switch (type.RandomTick)
            {
                case RandomTickKind.None:
                    Assert.Equal(0, type.RandomTickTargetId);
                    Assert.Equal(0, type.RandomTickBecomesId);
                    continue;
                case RandomTickKind.GrowDown:
                    Assert.True(type.SupportAbove, $"{type.Name} grows down but does not hang");
                    break;
                default:
                    Assert.NotEqual(0, type.RandomTickTargetId);
                    Assert.NotEqual(0, type.RandomTickBecomesId);
                    Assert.Equal(type.RandomTick == RandomTickKind.Soak, BlockType.IsFluid(type.RandomTickTargetId));
                    Assert.False(BlockType.IsFluid(type.RandomTickBecomesId));
                    break;
            }
            ticking++;
        }
        Assert.True(ticking > 0, "no block ticks at random");
    }
}
