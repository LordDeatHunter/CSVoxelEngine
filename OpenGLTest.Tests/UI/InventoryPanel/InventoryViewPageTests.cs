using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>Turning the side panel to a page: the equipment page lists only gear beside it, the crafting page leaves the list
/// alone; Tab and Shift+Tab step between the search fields on screen.</summary>
public sealed class InventoryViewPageTests
{
    [Fact]
    public void TheEquipmentPageNarrowsTheListToGear()
    {
        var view = new InventoryView();
        view.ShowPage(SidePage.Equipment);

        Assert.Equal(SidePage.Equipment, view.Page);
        Assert.Equal([InventoryCategory.Gear], view.ListedCategories());
    }

    [Fact]
    public void TheCraftingPageKeepsTheChosenCategory()
    {
        var view = new InventoryView();
        view.ShowOnly(InventoryCategory.Tools);
        view.ShowPage(SidePage.Crafting);

        Assert.Equal([InventoryCategory.Tools], view.ListedCategories());
    }

    [Theory]
    [InlineData(true, InventoryFocus.ChestSearch)]
    [InlineData(false, InventoryFocus.RecipeSearch)]
    public void TabWalksTheSearchFieldsOnScreenAndShiftTabWalksBack(bool chestOpen, InventoryFocus second)
    {
        var view = new InventoryView();
        view.ShowPage(SidePage.Crafting);
        foreach (var expected in new[] { InventoryFocus.Search, second, InventoryFocus.Search })
        {
            view.CycleFocus(chestOpen, back: false);
            Assert.Equal(expected, view.Focus);
        }

        view.Focus = InventoryFocus.None;
        foreach (var expected in new[] { second, InventoryFocus.Search, second })
        {
            view.CycleFocus(chestOpen, back: true);
            Assert.Equal(expected, view.Focus);
        }
    }
}
