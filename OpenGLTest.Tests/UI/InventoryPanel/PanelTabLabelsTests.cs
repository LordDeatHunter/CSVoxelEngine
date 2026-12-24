using System.Linq;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>The Craft tab's count: the recipes that can be crafted now out of the ones it lists, which in survival never
/// names how many recipes there are; creative, which lists every recipe, does.</summary>
public sealed class PanelTabLabelsTests
{
    public PanelTabLabelsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ASurvivalCraftTabCountsTheReadyRecipesOutOfTheOnesItLists()
    {
        foreach (var inventory in new[] { Inventory.Empty(), TestInventory.Stocked() })
        {
            var listed = inventory.ListedRecipes(creative: false);
            var subtitle = PanelTabLabels.Subtitle(inventory, InventoryCategory.Crafting, creative: false);
            Assert.Equal($"{listed.Count(inventory.CanCraft)}/{listed.Count}", subtitle);
        }
    }

    [Fact]
    public void ACreativeCraftTabCountsAgainstEveryRecipe()
    {
        var subtitle = PanelTabLabels.Subtitle(TestInventory.Stocked(), InventoryCategory.Crafting, creative: true);
        Assert.EndsWith($"/{ContentRegistry.CraftingRecipes.Count}", subtitle);
    }
}
