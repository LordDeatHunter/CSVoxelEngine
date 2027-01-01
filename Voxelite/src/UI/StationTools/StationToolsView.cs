using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.StationTools;

/// <summary>
/// A crafting station's window of tools, GL-free: whether it is up, the half of the station it was opened on, and a slot
/// per upgrade the station takes, as the world last showed them, plus the pointer for the hover look and the tooltip. What
/// a click does is <c>StationToolsInput</c>, what is drawn <c>StationToolsRenderer</c>. Main thread only.
/// </summary>
public sealed class StationToolsView
{
    public bool IsOpen { get; private set; }

    /// <summary>The cell of the half that was clicked.</summary>
    public (int X, int Y, int Z) Cell { get; private set; }

    /// <summary>The station's name.</summary>
    public string Title { get; set; } = "";

    /// <summary>A slot per upgrade, in the station's own order.</summary>
    public List<StationToolSlot> Slots { get; } = [];

    /// <summary>The pointer, canvas units, for the hover look.</summary>
    public Vector2? Hover { get; set; }

    public PanelTransition Transition { get; } = new();

    public void Open((int X, int Y, int Z) cell)
    {
        Cell = cell;
        IsOpen = true;
    }

    public void Close() => IsOpen = false;
}
