using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>
/// The [E] panel's fixed labels are never shrunk or cut on the reference canvas: each filter chip's title and its
/// count line fit the chip, and the side panel's page buttons fit with a three-digit recipe count, measured with the
/// game's real fonts (<see cref="UiFonts"/>).
/// </summary>
public sealed class InventoryTextFitTests
{
    private static readonly Vector2 Screen = UiCanvas.ReferenceSize;

    [Fact]
    public void EveryFilterChipTitleAndItsWidestCountFitTheChip()
    {
        var chip = InventoryPanelLayout.FilterRect(0, Screen).Size.X - 8f;
        foreach (var category in InventoryView.Filters)
        {
            var title = PanelTabLabels.Title(category).ToUpperInvariant();
            Assert.True(UiFonts.DisplayWidth(title, UiFonts.CountScale) <= chip, title);
            var count = $"{Inventory.CapacityOf(category)}/{Inventory.CapacityOf(category)}";
            Assert.True(UiFonts.BodyWidth(count, UiFonts.CountScale) <= chip, count);
        }
    }

    [Fact]
    public void ThePageButtonsFitTheirLabelsWithAThreeDigitRecipeCount()
    {
        foreach (var (page, label) in new[] { (SidePage.Crafting, "CRAFTING (999)"), (SidePage.Equipment, "EQUIPMENT") })
        {
            var button = SidePanelLayout.PageButton(page, Screen);
            Assert.True(UiFonts.DisplayWidth(label, UiFonts.CountScale) <= UiFonts.ButtonLabelRoom(button.Size.X), label);
        }
    }
}
