using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>Turning the side panel to a page: the equipment page lists only gear beside it, the crafting page leaves the list alone.</summary>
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
}
