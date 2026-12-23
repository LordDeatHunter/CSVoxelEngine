using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The steel chain (PR-6) as relations over the shipped content and the carburizer's rules: a
/// smeltery carburizes the bloomery's bloom with a baked fuel into the forge metal of every steel part, which comes off
/// the anvil hot and only water finishes it; no crafting recipe takes a hot part, no loot table drops any of it, and
/// the carburizer turns a pair into steel only while the bellows keeps its heat in the band, never losing a bloom.
/// </summary>
public sealed class SteelChainTests
{
    public SteelChainTests() => TestContent.EnsureLoaded();

    private static CarburizeProfile Profile =>
        BlockType.Types.Values.Select(t => t.Kiln?.Carburize).Single(c => c != null)!;

    // What is forged from steel alone: with something beside it on the anvil it is an alloy (rimesteel), a metal of its own
    private static List<WorkRecipe> SteelRecipes() =>
        ContentRegistry.WorkRecipes.Where(r => r.InputId == Profile.ResultId && r.ExtraId == 0).ToList();

    [Fact]
    public void TheSmelteryCarburizesTheBloomeriesBloomWithABakedFuel()
    {
        var profile = Profile;
        var bloomery = BlockType.Types.Values.Single(t => t.Bloomery != null).Bloomery!;
        Assert.Equal(bloomery.BloomId, profile.InputId);
        Assert.Contains(ContentRegistry.BakeRecipes, r => r.ResultId == profile.CarburizerId);
        // The carburizer's result is the only way to the steel bloom, which nothing crafts
        Assert.Null(ContentRegistry.RecipeForResult(profile.ResultId));
        Assert.Null(ContentRegistry.WorkRecipeForResult(profile.ResultId));
    }

    [Fact]
    public void EverySteelPartIsForgedHotAndOnlyWaterFinishesIt()
    {
        var forged = SteelRecipes();
        Assert.NotEmpty(forged);
        foreach (var recipe in forged)
        {
            var quench = ContentRegistry.QuenchRecipeForInput(recipe.ResultId);
            Assert.True(quench != null, $"{recipe.Name} comes off the anvil hot and water finishes it");
            Assert.DoesNotContain(ContentRegistry.Recipes, r => r.Ingredients.Any(i => i.AcceptedIds.Contains(recipe.ResultId)));
            Assert.Null(ContentRegistry.RecipeForResult(quench!.ResultId));
        }
        // The steel tools are hafted from quenched heads
        var quenched = forged.Select(r => ContentRegistry.QuenchRecipeForInput(r.ResultId)!.ResultId).ToHashSet();
        var tools = ItemRegistry.All.Where(i => i.ToolPower > 0 && ContentRegistry.RecipeForResult(i.Id) is { } r
            && r.Ingredients.Any(g => g.AcceptedIds.Any(quenched.Contains))).ToList();
        Assert.NotEmpty(tools);
    }

    [Fact]
    public void NoLootTableDropsAnyOfTheSteelChain()
    {
        var forged = SteelRecipes();
        var names = forged.Select(r => r.ResultId)
            .Concat(forged.Select(r => ContentRegistry.QuenchRecipeForInput(r.ResultId)!.ResultId))
            .Append(Profile.ResultId)
            .Select(id => SaveNames.NameOf(id)!)
            .ToList();
        foreach (var file in Directory.GetFiles(Path.Combine(TestContent.FindAssetsRoot(), "data", "loot"), "*.json"))
        {
            var text = File.ReadAllText(file);
            foreach (var name in names)
                Assert.False(text.Contains($"\"{name}\""), $"{Path.GetFileName(file)} drops {name}");
        }
    }

    [Fact]
    public void APairTurnsToSteelOnlyInTheHeatBandAndRunsBackColdWithoutLosingABloom()
    {
        var profile = Profile;
        var carb = new KilnCarburizer();
        Assert.True(carb.TryFit(profile));
        Assert.True(carb.TryLoad(profile.InputId, profile));
        Assert.True(carb.TryLoad(profile.CarburizerId, profile));
        Assert.False(carb.TryLoad(profile.ResultId, profile));

        // Cold (no bellows) a lit fire decays under the band: the unit never finishes and its progress stays at 0
        carb.Ignite();
        for (var t = 0f; t < profile.Seconds * 4; t += 0.1f)
            carb.Tick(0.1f, lit: true, profile);
        Assert.Equal(0, carb.Done);
        Assert.Equal(1, carb.Blooms);

        // Kept hot by landings once per cooldown, one pair becomes one steel bloom
        for (var t = 0f; t < profile.Seconds * 2 && carb.Done == 0; t += 0.1f)
        {
            carb.Press(3f);
            carb.Tick(0.1f, lit: true, profile);
        }
        Assert.Equal(1, carb.Done);
        Assert.Equal(0, carb.Blooms);
        Assert.Equal(0, carb.Coke);
    }

    [Fact]
    public void ALandingCountsOncePerCooldownAndASettleNotAtAll()
    {
        var carb = new KilnCarburizer();
        Assert.False(carb.Press(BloomeryConfig.BellowsMinFallBlocks * 0.5f));
        Assert.True(carb.Press(2f));
        Assert.False(carb.Press(2f));
        carb.Tick(BloomeryConfig.PumpCooldownSeconds, lit: true, Profile);
        Assert.True(carb.Press(2f));
    }

    [Fact]
    public void ABrokenSmelteryHandsBackEveryUnitItHeld()
    {
        var profile = Profile;
        var carb = new KilnCarburizer();
        Assert.True(carb.TryFit(profile));
        for (var i = 0; i < 3; i++) Assert.True(carb.TryLoad(profile.InputId, profile));
        for (var i = 0; i < 2; i++) Assert.True(carb.TryLoad(profile.CarburizerId, profile));
        carb.Done = 1;
        var spilled = new List<ushort>();
        carb.Spill(spilled, profile);
        Assert.Equal(3, spilled.Count(id => id == profile.InputId));
        Assert.Equal(2, spilled.Count(id => id == profile.CarburizerId));
        Assert.Equal(1, spilled.Count(id => id == profile.ResultId));
        Assert.Equal(1, spilled.Count(id => id == profile.Fitting!.ItemId));
        Assert.True(carb.IsEmpty);
        Assert.False(carb.Fitted);
    }

    [Fact]
    public void TheSmelteryTakesNothingToCarburizeUntilItsFoundPartIsFittedAndTakesThePartOnce()
    {
        var profile = Profile;
        Assert.NotNull(profile.Fitting);
        // The part is found, never made
        Assert.Null(ContentRegistry.RecipeForResult(profile.Fitting!.ItemId));
        Assert.Null(ContentRegistry.WorkRecipeForResult(profile.Fitting.ItemId));
        var carb = new KilnCarburizer();
        Assert.False(carb.TryLoad(profile.InputId, profile));
        Assert.False(carb.TryLoad(profile.CarburizerId, profile));
        Assert.True(carb.TryFit(profile));
        Assert.False(carb.TryFit(profile));
        Assert.True(carb.TryLoad(profile.InputId, profile));
    }
}
