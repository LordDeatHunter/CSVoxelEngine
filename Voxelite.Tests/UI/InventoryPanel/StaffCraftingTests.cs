using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>Crafting with a staff as an ingredient spends the least-bound instance, so bound spells are kept.</summary>
public sealed class StaffCraftingTests
{
    public StaffCraftingTests() => TestContent.EnsureLoaded();

    [Fact]
    public void CraftingConsumesAnUnboundStaffBeforeABoundOne()
    {
        var recipe = ContentRegistry.CraftingRecipes.First(r =>
            r.Ingredients.Any(i => !i.IsTag && ItemRegistry.TryGet(i.Id) is StaffItem));
        var staffIngredient = recipe.Ingredients.First(i => !i.IsTag && ItemRegistry.TryGet(i.Id) is StaffItem);
        var staff = (StaffItem)ItemRegistry.TryGet(staffIngredient.Id)!;

        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(staff.Id, staffIngredient.Count + 1));
        var instances = inventory.ToolEntries().Where(t => t.ItemId == staff.Id).Select(t => t.InstanceId).ToArray();
        var boundInstance = instances[0];
        var circles = default(StaffCirclesComponent).With(0, SpellCircle.Of(ArcanaRegistry.Catalog.Base[0]));
        inventory.GetToolStack(boundInstance)!.Set(circles);
        foreach (var ingredient in recipe.Ingredients.Where(i => i.Id != staff.Id || i.IsTag))
            Assert.True(inventory.Add(ingredient.AcceptedIds[0], ingredient.Count));

        Assert.True(inventory.TryCraft(recipe));

        Assert.Equal(circles, inventory.GetToolStack(boundInstance)?.Get<StaffCirclesComponent>());
        foreach (var unbound in instances.Skip(1))
            Assert.Null(inventory.GetToolStack(unbound));
    }
}
