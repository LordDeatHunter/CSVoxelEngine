using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The bread chain (plans/TODO.md P-12) as relations over the shipped content: whatever the quern grinds into a
/// water-wetted item (grain into flour, flour into dough) ends, on a campfire and in a kiln's bake chamber alike, as
/// one food, and only the end of the chain is eaten.
/// </summary>
public sealed class GrainChainTests
{
    public GrainChainTests() => TestContent.EnsureLoaded();

    // The wetting steps that lead to something a fire cooks: flour into dough
    private static IEnumerable<CrushRecipe> Wettings =>
        ContentRegistry.QuenchRecipes.Where(r => ContentRegistry.CookRecipeForInput(r.ResultId) != null);

    [Fact]
    public void GroundGrainWetsAndCooksIntoFoodAndOnlyTheLastStepIsEaten()
    {
        Assert.NotEmpty(Wettings);
        foreach (var wetting in Wettings)
        {
            var grains = ContentRegistry.CrushRecipes.Where(r => r.ResultId == wetting.InputId).ToList();
            Assert.NotEmpty(grains);
            var food = Assert.IsType<HealItem>(ItemRegistry.TryGet(ContentRegistry.CookRecipeForInput(wetting.ResultId)!.ResultId));
            Assert.True(food.Heals > 0);
            // Grain, flour and dough are steps, not food
            foreach (var step in grains.Select(g => g.InputId).Append(wetting.InputId).Append(wetting.ResultId))
                Assert.IsNotType<HealItem>(ItemRegistry.TryGet(step));
        }
    }

    [Fact]
    public void AKilnBakesTheDoughIntoWhatACampfireDoesAndNoSlower()
    {
        foreach (var wetting in Wettings)
        {
            var cooked = ContentRegistry.CookRecipeForInput(wetting.ResultId)!;
            var baked = ContentRegistry.BakeRecipeForInput(wetting.ResultId);
            Assert.NotNull(baked);
            Assert.Equal(cooked.ResultId, baked.ResultId);
            Assert.Equal(cooked.ResultCount, baked.ResultCount);
            Assert.True(baked.CookSeconds <= cooked.CookSeconds);
        }
    }

    [Fact]
    public void FoodThatTakesAQuernWaterAndAFireHealsMoreThanFoodEatenAsFound()
    {
        // Food eaten as found: no recipe of any kind makes it (an apple off its tree)
        var made = ContentRegistry.CookRecipes.Select(r => r.ResultId)
            .Concat(ContentRegistry.BakeRecipes.Select(r => r.ResultId))
            .Concat(ContentRegistry.Recipes.Select(r => r.ResultId))
            .Concat(BlockType.Types.Values.Select(t => t.StageWork?.GivesId ?? 0)).ToHashSet();
        var found = ItemRegistry.All.OfType<HealItem>().Where(i => !made.Contains(i.Id)).ToList();
        Assert.NotEmpty(found);
        foreach (var wetting in Wettings)
        {
            var food = (HealItem)ItemRegistry.TryGet(ContentRegistry.CookRecipeForInput(wetting.ResultId)!.ResultId)!;
            Assert.All(found, raw => Assert.True(food.Heals > raw.Heals, $"{food.Name} heals no more than {raw.Name}"));
        }
    }
}
