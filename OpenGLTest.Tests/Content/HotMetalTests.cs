using System;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The hot forms of the metal pieces (<see cref="HotMetals"/>): everything the forge takes or makes and every metal cast has
/// one, what is no metal has none, a hot form is of no use but on an anvil, and the lists players browse leave it out.
/// </summary>
public sealed class HotMetalTests
{
    public HotMetalTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryForgeInputAndResultAndEveryMetalCastItemHasAHotForm()
    {
        foreach (var recipe in ContentRegistry.WorkRecipes.Where(r => r.Hot))
        {
            Assert.True(HotMetals.IsHot(recipe.TakenId), $"{recipe.Name} is worked cold");
            Assert.True(HotMetals.IsHot(recipe.GivenId), $"{recipe.Name} comes off cold");
            Assert.False(recipe.TakesInput(recipe.InputId), $"{recipe.Name} takes cold metal");
        }
        foreach (var cast in ContentRegistry.CastRecipesList.Where(c => ItemRegistry.IsItem(c.ResultId)))
            Assert.Equal(cast.GivenId != cast.ResultId, HotMetals.CanHeat(cast.ResultId));
        Assert.Contains(ContentRegistry.CastRecipesList, c => HotMetals.IsHot(c.GivenId));
        // Glass and latex are cast in the same molds and stay what they are
        foreach (var name in new[] { "glass", "latex" })
        {
            var material = ContentRegistry.MoltenMaterialByName(name)!.Id;
            Assert.All(ContentRegistry.CastRecipesList.Where(c => c.MaterialId == material), c => Assert.Equal(c.ResultId, c.GivenId));
        }
    }

    [Fact]
    public void AHotFormIsDrawnAsItsColdItemAndDoesNothingItDoes()
    {
        Assert.NotEmpty(HotMetals.Pairs);
        foreach (var (coldId, hotId) in HotMetals.Pairs)
        {
            var (cold, hot) = (ItemRegistry.TryGet(coldId)!, ItemRegistry.TryGet(hotId)!);
            Assert.Equal(cold.TexturePath, hot.TexturePath);
            Assert.Equal((coldId, hotId), (HotMetals.ColdOf(hotId), HotMetals.HotOf(coldId)));
            Assert.IsNotType<GearItem>(hot);
            Assert.False(hot.IsTool, $"{hot.Name} is a tool");
            Assert.False(Inventory.IsInstanceKind(hotId), $"{hot.Name} does not stack");
            Assert.DoesNotContain(ContentRegistry.Recipes, r => r.Ingredients.Any(i => i.AcceptedIds.Contains(hotId)));
            Assert.DoesNotContain(ContentRegistry.Tags.Values, tag => tag.Contains(hotId));
        }
    }

    [Fact]
    public void AHotPieceMeltsLikeItsColdOne()
    {
        foreach (var (cold, hot) in HotMetals.Pairs)
            Assert.Same(ContentRegistry.MeltRecipeForInput(cold), ContentRegistry.MeltRecipeForInput(hot));
    }

    [Fact]
    public void TheCreativeListLeavesHotMetalOut()
    {
        Assert.DoesNotContain(CreativeCatalog.Entries(Enum.GetValues<InventoryCategory>(), Inventory.Empty()), e => HotMetals.IsHot(e.Id));
    }
}
