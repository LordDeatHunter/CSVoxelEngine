using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Spells;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// What an aspect file must be (<see cref="AspectLoader.Compile"/>), and what the shipped aspects must add up
/// to: every rune a player can learn is taught by some aspect, and every stage can be reached.
/// </summary>
public class AspectLoaderTests
{
    private static readonly SpellPart Fire = SpellPartLoader.Compile(SpellPartKind.Element, "fire",
        new SpellPartDefinition { CostShare = 0.1f, Complexity = 1f, Tags = ["basic"] }, "test/fire.json");

    private static readonly SpellPart Feather = SpellPartLoader.Compile(SpellPartKind.Reagent, "feather",
        new SpellPartDefinition { Item = "a" }, "test/feather.json", itemId: _ => 1);

    private static ushort? ItemId(string name) => name.Length == 1 ? (ushort)name[0] : null;

    private static SpellPart? Part(string key) => key == Fire.Key ? Fire : key == Feather.Key ? Feather : null;

    private static AspectDefinition Valid() => new()
    {
        Items = new Dictionary<string, int> { ["a"] = 2, ["b"] = 1, ["c"] = 3 },
        Stages = [new AspectStageDefinition { Studies = 2, Teaches = [Fire.Key] }],
    };

    private static Aspect Compile(AspectDefinition definition) =>
        AspectLoader.Compile("test", definition, "aspects/test.json", ItemId, Part);

    private static void Refused(Action<AspectDefinition> breakIt)
    {
        var definition = Valid();
        breakIt(definition);
        Assert.Contains("aspects/test.json", Assert.Throws<InvalidOperationException>(() => Compile(definition)).Message);
    }

    [Fact]
    public void AnAspectKeepsItsItemsCountsAndStages()
    {
        var aspect = Compile(Valid());

        Assert.Equal(new[] { 2, 1, 3 }, aspect.Items.Select(i => i.Count));
        Assert.All(aspect.Items, i => Assert.Equal(i.Count, aspect.CountOf(i.Id)));
        Assert.Equal(0, aspect.CountOf(ItemId("z")!.Value));
        Assert.Same(Fire, Assert.Single(Assert.Single(aspect.Stages).Teaches));
    }

    [Fact]
    public void ProgressCountsOnlyTheAspectsOwnItemsAndMasteryIsItsLastStage()
    {
        var aspect = Compile(Valid());
        var studied = new HashSet<ushort> { ItemId("z")!.Value };
        Assert.Equal(0, aspect.Studies(studied));

        var reached = 0;
        foreach (var item in aspect.Items)
        {
            studied.Add(item.Id);
            reached++;
            Assert.Equal(reached, aspect.Studies(studied));
            Assert.Equal(reached >= aspect.Stages[^1].Studies, aspect.IsMastered(studied));
        }
    }

    [Fact]
    public void ABrokenAspectNamesItsFile()
    {
        Refused(d => d.Items = null);
        Refused(d => d.Items = new Dictionary<string, int>());
        Refused(d => d.Items!["unknown item"] = 1);
        Refused(d => d.Items!["a"] = 0);
        Refused(d => d.Stages = null);
        Refused(d => d.Stages = []);
        Refused(d => d.Stages![0].Studies = 0);
        Refused(d => d.Stages![0].Studies = d.Items!.Count + 1);
        Refused(d => d.Stages!.Add(new AspectStageDefinition { Studies = d.Stages[0].Studies, Teaches = [Fire.Key] }));
        Refused(d => d.Stages![0].Teaches = []);
        Refused(d => d.Stages![0].Teaches = ["element/unknown"]);
        Refused(d => d.Stages![0].Teaches = [Feather.Key]);
        Refused(d => d.Color = [1f, 0f]);
        Refused(d => d.Color = [1f, 0f, 2f]);
    }

    [Fact]
    public void EveryShippedRuneIsTaughtByAnAspect()
    {
        TestContent.EnsureLoaded();
        Assert.NotEmpty(AspectRegistry.All);
        var taught = AspectRegistry.All.SelectMany(a => a.Stages).SelectMany(s => s.Teaches).Select(p => p.Key)
            .ToHashSet();

        foreach (var part in SpellPartRegistry.All.Where(p => p.Kind != SpellPartKind.Reagent))
            Assert.True(taught.Contains(part.Key), $"No aspect teaches {part.Key}.");
    }

    [Fact]
    public void TheRegistryFindsAnItemsAspects()
    {
        TestContent.EnsureLoaded();
        foreach (var aspect in AspectRegistry.All)
        {
            Assert.Same(aspect, AspectRegistry.TryGet(aspect.Name));
            Assert.All(aspect.Items, item => Assert.Contains(aspect, AspectRegistry.ForItem(item.Id)));
        }
        Assert.Empty(AspectRegistry.ForItem(BlockType.Air));
    }
}
