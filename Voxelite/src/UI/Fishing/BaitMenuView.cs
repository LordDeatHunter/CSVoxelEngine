using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Fishing;

/// <summary>
/// The fishing rod's bait menu (a crouched right-click with a rod), GL-free: whether it is up, the bait the inventory
/// holds (<see cref="RodBaiting.BaitsIn"/>), the bait on the rod's hook now and the pointer for the hover look. What a
/// click does is <c>FishingInput</c>, what is drawn <c>BaitMenuRenderer</c>. Main thread only.
/// </summary>
public sealed class BaitMenuView
{
    /// <summary>Whether the menu is up (it owns the mouse while it is).</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Every bait kind the inventory holds, with its count, in the order the cards show them.</summary>
    public IReadOnlyList<(ushort Id, int Count)> Baits { get; private set; } = [];

    /// <summary>The bait on the rod's hook now.</summary>
    public RodBait Current { get; private set; }

    /// <summary>The pointer in canvas units, for the hover look; null when there is none.</summary>
    public Vector2? Hover { get; set; }

    /// <summary>The menu's open and close easing, stepped by the UI pass.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>Puts the menu up; its contents arrive with <see cref="Show"/>.</summary>
    public void Open()
    {
        IsOpen = true;
        Baits = [];
        Current = default;
    }

    /// <summary>Shows the inventory's bait and the hook's.</summary>
    public void Show(IReadOnlyList<(ushort Id, int Count)> baits, RodBait current)
    {
        Baits = baits;
        Current = current;
    }

    /// <summary>Puts the menu down.</summary>
    public void Close()
    {
        IsOpen = false;
        Hover = null;
    }
}
