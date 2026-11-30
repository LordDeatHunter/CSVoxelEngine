using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// Where the machines sit on the metal ladder, as relations over the shipped recipes: the power sources and the first
/// machines are post-bronze (nothing in their crafting tree comes off the anvil), and the sawmill is steel tier (a part
/// forged from the steel bloom).
/// </summary>
public sealed class MachineTierTests
{
    public MachineTierTests() => TestContent.EnsureLoaded();

    private static readonly string[] PostBronze = ["hand_crank", "water_wheel", "crusher", "windmill", "ore_washer", "gearbox", "clutch"];

    // Every item a forge recipe makes out of a bloom (iron) or a steel bloom, and what quenching makes of it
    private static HashSet<ushort> Forged(ushort bloom)
    {
        var made = ContentRegistry.WorkRecipes.Where(r => r.InputId == bloom).Select(r => r.ResultId).ToList();
        return made.Concat(made.Select(id => ContentRegistry.QuenchRecipeForInput(id)?.ResultId ?? 0))
            .Where(id => id != 0).ToHashSet();
    }

    private static ushort IronBloom => BlockType.Types.Values.Single(t => t.Bloomery != null).Bloomery!.BloomId;

    private static ushort SteelBloom => BlockType.Types.Values.Select(t => t.Kiln?.Carburize).Single(c => c != null)!.ResultId;

    // The crafting recipes a result is made by, its own and every crafted ingredient's, down to what is not crafted
    private static List<CraftingRecipe> Tree(string blockName)
    {
        var tree = new List<CraftingRecipe>();
        var seen = new HashSet<ushort>();
        var open = new Stack<ushort>([ContentRegistry.RequireBlock(blockName).Id]);
        while (open.Count > 0)
        {
            var id = open.Pop();
            if (!seen.Add(id) || ContentRegistry.RecipeForResult(id) is not { } recipe) continue;
            tree.Add(recipe);
            foreach (var ingredient in recipe.Ingredients)
            foreach (var accepted in ingredient.AcceptedIds)
                open.Push(accepted);
        }
        return tree;
    }

    private static IEnumerable<ushort> Ingredients(IEnumerable<CraftingRecipe> tree) =>
        tree.SelectMany(r => r.Ingredients).SelectMany(i => i.AcceptedIds);

    [Fact]
    public void ThePowerSourcesAndTheCrusherNeedNothingForgedOnTheAnvil()
    {
        var forged = Forged(IronBloom);
        forged.UnionWith(Forged(SteelBloom));
        Assert.NotEmpty(forged);
        foreach (var name in PostBronze)
        {
            var tree = Tree(name);
            Assert.NotEmpty(tree);
            Assert.DoesNotContain(Ingredients(tree), forged.Contains);
        }
    }

    [Fact]
    public void TheSteamEngineNeedsAPartForgedFromTheSteelBloom() =>
        Assert.Contains(Ingredients(Tree("steam_engine")), Forged(SteelBloom).Contains);

    [Fact]
    public void TheStampMillsFramesNeedAPartForgedFromABloom() =>
        Assert.Contains(Ingredients(Tree("stamp_mill_frame")), Forged(IronBloom).Contains);

    [Theory]
    [InlineData(MachineKind.Saw)]
    [InlineData(MachineKind.Hammer)]
    [InlineData(MachineKind.Assemble)]
    public void TheSteelMachinesNeedAPartForgedFromTheSteelBloom(MachineKind kind)
    {
        foreach (var machine in BlockType.Types.Values.Where(t => t.Power?.Machine == kind))
            Assert.Contains(Ingredients(Tree(machine.Name)), Forged(SteelBloom).Contains);
    }
}
