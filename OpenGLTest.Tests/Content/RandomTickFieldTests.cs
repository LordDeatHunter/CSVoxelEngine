using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The <c>randomTick</c> block field at load: an unknown behavior is refused, a behavior that acts on other
/// blocks must name both of them and one that does not must name neither, only a hanging block grows
/// down, farmland keeps its moisture in exactly two stages, only a harvestable block ripens and only a block with
/// layers to lose or a <c>meltsTo</c> melts; the shipped
/// random-ticking blocks link to registered blocks the way their behavior reads them.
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
        { "farmland", "water", null, true },
        { "ripen", "dirt", null, true },
        { "melt", null, "water", false },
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
    public void FarmlandNeedsItsTwoMoistureStagesAndRipeningNeedsAHarvest()
    {
        var model = System.Text.Json.JsonDocument.Parse("\"block/cube_all\"").RootElement;
        var farmland = Ticking("farmland", "water", "dirt");
        Assert.Throws<InvalidOperationException>(() => BlockFieldRules.ParseRandomTick(farmland, false, "soil.json"));
        farmland.Stages = [model, model];
        Assert.Equal(RandomTickKind.Farmland, BlockFieldRules.ParseRandomTick(farmland, false, "soil.json"));
        farmland.Stages = [model, model, model];
        Assert.Throws<InvalidOperationException>(() => BlockFieldRules.ParseRandomTick(farmland, false, "soil.json"));

        var ripen = Ticking("ripen");
        Assert.Throws<InvalidOperationException>(() => BlockFieldRules.ParseRandomTick(ripen, false, "plant.json"));
        ripen.Harvest = new HarvestDefinition { Loot = "cotton_plant", Ripe = 0, Reset = 1 };
        Assert.Equal(RandomTickKind.Ripen, BlockFieldRules.ParseRandomTick(ripen, false, "plant.json"));
    }

    [Fact]
    public void OnlyABlockWithLayersToLoseOrAMeltsToMelts()
    {
        Assert.Throws<InvalidOperationException>(() => BlockFieldRules.ParseRandomTick(Ticking("melt"), false, "stone.json"));
        var layered = Ticking("melt");
        layered.StackMax = 8;
        Assert.Equal(RandomTickKind.Melt, BlockFieldRules.ParseRandomTick(layered, false, "drift.json"));
        var melting = Ticking("melt");
        melting.MeltsTo = "water";
        Assert.Equal(RandomTickKind.Melt, BlockFieldRules.ParseRandomTick(melting, false, "frost.json"));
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
                case RandomTickKind.Ripen:
                    Assert.NotNull(type.Harvest);
                    Assert.Equal(0, type.RandomTickTargetId);
                    break;
                case RandomTickKind.Age:
                    // Its first stage waits for a hand, so something has to move it out of there
                    Assert.NotNull(type.StageWork);
                    Assert.NotEqual(0, type.RandomTickBecomesId);
                    Assert.Equal(0, type.RandomTickTargetId);
                    break;
                case RandomTickKind.Melt:
                    Assert.True(type.StackMax >= 2 || type.MeltsToId != 0, $"{type.Name} melts with nothing to melt");
                    Assert.Equal(0, type.RandomTickTargetId);
                    break;
                default:
                    Assert.NotEqual(0, type.RandomTickTargetId);
                    Assert.NotEqual(0, type.RandomTickBecomesId);
                    Assert.Equal(type.RandomTick is RandomTickKind.Soak or RandomTickKind.Farmland,
                        BlockType.IsFluid(type.RandomTickTargetId));
                    Assert.False(BlockType.IsFluid(type.RandomTickBecomesId));
                    break;
            }
            ticking++;
        }
        Assert.True(ticking > 0, "no block ticks at random");
    }
}
