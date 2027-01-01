using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Waystones;

/// <summary>
/// Stack component of a bound waystone scroll (<see cref="Items.WaystoneScrollItem"/>): the cell of the waystone it leads
/// to and the name that waystone had when it was bound. A scroll without one is empty. Saved as <c>ToolData.Scroll</c>.
/// </summary>
public readonly record struct WaystoneScrollComponent(int X, int Y, int Z, string Name)
{
    /// <summary>Binds <paramref name="scroll"/> to this waystone and names it after it.</summary>
    public void WriteOn(ItemStack scroll)
    {
        scroll.Set(this);
        scroll.Rename($"Scroll to {Name}");
    }
}
