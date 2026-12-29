using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

public sealed class CraftingTests
{
    public CraftingTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TryCraftConsumesIngredientsAndAddsPickaxe()
    {
        var inventory = TestInventory.Stocked();
        // The quern's cobblestone on hand, so only the branch below decides whether it is craftable
        var quern = ContentRegistry.RecipeByName("quern")!;
        foreach (var ingredient in quern.Ingredients)
            if (BlockType.ById[ingredient.AcceptedIds[0]] != null)
                inventory.Add(ingredient.AcceptedIds[0], ingredient.Count, autoEquip: false);
        var baseline = Craftable(inventory);
        var flint = ContentRegistry.RequireItem("flint").Id;
        var branch = ContentRegistry.RequireItem("branch").Id;
        var vine = ContentRegistry.RequireItem("vine").Id;
        var pickaxe = ContentRegistry.RequireItem("primitive_pickaxe").Id;
        var recipe = ContentRegistry.RecipeForResult(pickaxe)!;

        Assert.False(inventory.TryCraft(recipe));

        Assert.True(inventory.Add(flint));
        Assert.True(inventory.Add(branch));
        Assert.True(inventory.Add(vine, 2));
        var firestarter = ContentRegistry.RecipeForResult(ContentRegistry.RequireItem("firestarter").Id)!;
        var axe = ContentRegistry.RecipeForResult(ContentRegistry.RequireItem("primitive_axe").Id)!;
        var craftable = Craftable(inventory);
        Assert.DoesNotContain(recipe, baseline);
        Assert.Contains(firestarter, craftable);
        Assert.Contains(axe, craftable);
        Assert.Contains(recipe, craftable);
        Assert.Contains(quern, craftable);

        Assert.True(inventory.TryCraft(recipe));
        Assert.Equal(0, inventory.CountFor(flint));
        Assert.Equal(0, inventory.CountFor(branch));
        Assert.Equal(0, inventory.CountFor(vine));
        Assert.Equal(1, inventory.CountFor(pickaxe));
        Assert.Equal(baseline, Craftable(inventory));
    }

    private static CraftingRecipe[] Craftable(Inventory inventory) =>
        [.. ContentRegistry.CraftingRecipes.Where(inventory.CanCraft)];

    [Fact]
    public void TryCraftStillFitsWhenThePoolIsFull()
    {
        var inventory = TestInventory.Stocked();
        var flint = ContentRegistry.RequireItem("flint").Id;
        // A material made of materials: its ingredients and its result share one room
        var recipe = ContentRegistry.RecipeByName("bandage")!;
        var cotton = Assert.Single(recipe.Ingredients);
        Assert.Equal(Inventory.RoomOf(cotton.Id), Inventory.RoomOf(recipe.ResultId));

        // Fill the pool to exactly full whatever the starting stock holds, so the
        // craft below only fits because its ingredients free the room first.
        Assert.True(inventory.Add(flint, Inventory.MiscCapacity - inventory.UsedOf(InventoryCategory.Misc) - cotton.Count));
        Assert.True(inventory.Add(cotton.Id, cotton.Count));
        Assert.Equal(Inventory.MiscCapacity, inventory.UsedOf(InventoryCategory.Misc));

        Assert.True(inventory.CanCraft(recipe));
        Assert.True(inventory.TryCraft(recipe));
        Assert.Equal(recipe.ResultCount, inventory.CountFor(recipe.ResultId));
    }

    [Fact]
    public void TagIngredientPoolsEveryMemberStock()
    {
        var inventory = TestInventory.Stocked();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var cobble = ContentRegistry.RequireBlock("cobblestone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var recipe = new CraftingRecipe("test_rock",
            dirt, 1, [new CraftingRecipe.Ingredient(0, 2, "test_rock", [stone, cobble])]);

        Assert.True(recipe.Ingredients[0].IsTag);
        Assert.True(recipe.Ingredients[0].Accepts(stone));
        Assert.True(recipe.Ingredients[0].Accepts(cobble));
        Assert.False(recipe.Ingredients[0].Accepts(dirt));

        // The greedy spend takes stone first: half the stock in crafts drains the stone, and the
        // next one spills over into cobblestone, proving the pool spans both members.
        for (var i = 0; i < TestInventory.StartingStock / 2; i++)
            Assert.True(inventory.TryCraft(recipe));
        Assert.Equal(0, inventory.CountFor(stone));
        Assert.Equal(TestInventory.StartingStock, inventory.CountFor(cobble));
        Assert.True(inventory.TryCraft(recipe));
        Assert.Equal(TestInventory.StartingStock - 2, inventory.CountFor(cobble));
    }

    [Fact]
    public void BatchCraftRefusesAPickWithoutStock()
    {
        var inventory = TestInventory.Stocked();
        var flint = ContentRegistry.RequireItem("flint").Id;
        var branch = ContentRegistry.RequireItem("branch").Id;
        var vine = ContentRegistry.RequireItem("vine").Id;
        var pickaxe = ContentRegistry.RequireItem("primitive_pickaxe").Id;
        var recipe = ContentRegistry.RecipeForResult(pickaxe)!;

        Assert.True(inventory.Add(flint));
        Assert.True(inventory.Add(branch));
        Assert.True(inventory.Add(vine, 2));

        // Only one set on hand: a batch of two fails and consumes nothing.
        Assert.False(inventory.TryCraft(recipe, 2, (index, ingredient) => ingredient.Id));
        Assert.Equal(1, inventory.CountFor(flint));
        Assert.Equal(0, inventory.CountFor(pickaxe));
    }
}
