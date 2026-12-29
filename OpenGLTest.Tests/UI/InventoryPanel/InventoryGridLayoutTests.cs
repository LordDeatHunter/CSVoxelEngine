using System.Numerics;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>The inventory's grid view: a click lands on the cell that was drawn, whatever the canvas and the scroll.</summary>
public class InventoryGridLayoutTests
{
    [Theory]
    [InlineData(1280f, 720f)]
    [InlineData(1920f, 1080f)]
    [InlineData(2560f, 1080f)]
    public void EveryCellIsHitWhereItIsDrawnAndStaysClearOfTheScrollbar(float width, float height)
    {
        var screen = new Vector2(width, height);
        var shape = new ListShape(200, Grid: true);
        var bottom = InventoryPanelLayout.ListTop + InventoryPanelLayout.ListHeight(screen);
        for (var index = 0; index < shape.Count; index++)
        {
            var offset = InventoryPanelLayout.OffsetToReveal(index, 0f, shape, screen);
            var cell = InventoryGridLayout.CellRect(index, offset, screen);

            Assert.Equal(index, InventoryPanelLayout.EntryAt(cell.Center, screen, offset, shape));
            Assert.True(cell.Top >= InventoryPanelLayout.ListTop && cell.Bottom <= bottom);
            Assert.True(cell.Left >= InventoryPanelLayout.RowLeft && cell.Right <= InventoryPanelLayout.ScrollbarHitLeft(screen));
            var (first, end) = InventoryPanelLayout.VisibleRange(offset, shape, screen);
            Assert.InRange(index, first, end - 1);
        }
    }
}
