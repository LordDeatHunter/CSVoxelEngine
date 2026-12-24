using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>
/// The survival crafting page: it lists what the materials on hand lead to, ready or not, and a recipe's card feeds by
/// itself every ingredient that only one item fits, leaving the ones with a choice to the player.
/// </summary>
public sealed class CraftingInReachTests
{
    public CraftingInReachTests() => TestContent.EnsureLoaded();

    private static bool Uses(CraftingRecipe recipe, ushort id) => recipe.Ingredients.Any(i => i.Accepts(id));

    // A hand recipe of stackables whose ingredients share no item, "choice" telling whether one of them has alternatives
    private static CraftingRecipe HandRecipe(bool choice, int ingredients = 1) =>
        ContentRegistry.CraftingRecipes.First(r => !r.NeedsStation && r.Ingredients.Length >= ingredients
            && r.Ingredients.Any(i => i.HasAlternatives) == choice
            && r.Ingredients.SelectMany(i => i.AcceptedIds).Distinct().Count() == r.Ingredients.Sum(i => i.AcceptedIds.Length)
            && r.Ingredients.All(i => Inventory.CategoryOf(i.AcceptedIds[0]) is InventoryCategory.Blocks or InventoryCategory.Misc));

    private static void Stock(Inventory inventory, CraftingRecipe recipe, int crafts)
    {
        foreach (var ingredient in recipe.Ingredients)
            Assert.True(inventory.Add(ingredient.AcceptedIds[0], ingredient.Count * crafts));
    }

    [Fact]
    public void ThePageListsWhatTheMaterialsLeadToWithTheReadyOnesFirst()
    {
        Assert.Empty(Inventory.Empty().ListedRecipes(creative: false));

        var inventory = Inventory.Empty();
        var recipe = HandRecipe(choice: false, ingredients: 2);
        var material = recipe.Ingredients[0].AcceptedIds[0];
        Assert.True(inventory.Add(material, recipe.Ingredients[0].Count));
        var listed = inventory.ListedRecipes(creative: false);
        Assert.False(inventory.CanCraft(recipe));
        Assert.Contains(recipe, listed);
        Assert.Equal(ContentRegistry.CraftingRecipes.Where(r => Uses(r, material)).ToHashSet(), listed.ToHashSet());

        Stock(inventory, recipe, 1);
        var ready = inventory.ListedRecipes(creative: false).Select(inventory.CanCraft).ToArray();
        Assert.Contains(true, ready);
        Assert.Equal(ready.OrderByDescending(r => r), ready);
    }

    [Fact]
    public void ARecipeWithItsMaterialsOnHandCountsAsSuchEvenAwayFromItsStation()
    {
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.NeedsStation && r.Ingredients.Length > 1
            && r.Ingredients.All(i => Inventory.CategoryOf(i.AcceptedIds[0]) is InventoryCategory.Blocks or InventoryCategory.Misc));
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(recipe.Ingredients[0].AcceptedIds[0], recipe.Ingredients[0].Count));
        Assert.False(inventory.HasMaterials(recipe));

        Stock(inventory, recipe, 1);
        Assert.True(inventory.HasMaterials(recipe));
        Assert.False(inventory.CanCraft(recipe));
    }

    [Fact]
    public void ACardWithNoChoicesFeedsItselfAndFollowsTheBatch()
    {
        var inventory = Inventory.Empty();
        var recipe = HandRecipe(choice: false);
        Stock(inventory, recipe, 2);
        var session = new CraftingSession();
        session.Select(recipe);

        session.AutoFeed(inventory);
        Assert.True(session.IsReady(inventory));
        session.SetBatch(2);
        session.AutoFeed(inventory);
        Assert.True(session.IsReady(inventory));

        // More than the stock covers: all of it is fed and nothing beyond it
        session.SetBatch(3);
        session.AutoFeed(inventory);
        Assert.False(session.IsReady(inventory));
        for (var i = 0; i < recipe.Ingredients.Length; i++)
            Assert.Equal(inventory.CountFor(recipe.Ingredients[i].AcceptedIds[0]), session.FedAt(i).Count);

        session.SetBatch(1);
        session.AutoFeed(inventory);
        for (var i = 0; i < recipe.Ingredients.Length; i++)
            Assert.Equal(session.NeedAt(i), session.FedAt(i).Count);
        Assert.True(session.Craft(inventory));
    }

    [Fact]
    public void AnIngredientWithAChoiceWaitsForThePlayer()
    {
        var inventory = Inventory.Empty();
        var recipe = HandRecipe(choice: true);
        Stock(inventory, recipe, 1);
        var session = new CraftingSession();
        session.Select(recipe);
        session.AutoFeed(inventory);

        for (var i = 0; i < recipe.Ingredients.Length; i++)
            Assert.Equal(recipe.Ingredients[i].HasAlternatives ? 0 : session.NeedAt(i), session.FedAt(i).Count);
        Assert.False(session.IsReady(inventory));
    }
}
