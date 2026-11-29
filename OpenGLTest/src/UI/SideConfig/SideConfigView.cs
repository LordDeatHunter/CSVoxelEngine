using System.Numerics;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.SideConfig;

/// <summary>
/// The wrench's side configuration panel (plans/TODO.md P-20), GL-free: whether it is up, the pipe or machine it was opened
/// on, and per side (<see cref="SideRoles.Faces"/> order) its role, whether it connects (a pipe's) and what stands against
/// it, as the world last showed them, plus the pointer for the hover look. What a click does is <c>SideConfigInput</c>,
/// what is drawn <c>SideConfigRenderer</c>. Owned by <c>SideConfigInput</c>; main thread only.
/// </summary>
public sealed class SideConfigView
{
    public bool IsOpen { get; private set; }

    /// <summary>The configured cell.</summary>
    public (int X, int Y, int Z) Cell { get; private set; }

    /// <summary>Whether it is a pipe (its sides also connect or not) rather than a machine.</summary>
    public bool IsPipe { get; set; }

    /// <summary>The configured block's name.</summary>
    public string Title { get; set; } = "";

    /// <summary>Each side's role.</summary>
    public SideRole[] Roles { get; } = new SideRole[6];

    /// <summary>Each side's connection (a pipe's; always true on a machine).</summary>
    public bool[] Connected { get; } = new bool[6];

    /// <summary>The name of what stands against each side, or null for nothing a pipe or machine works with.</summary>
    public string?[] Neighbors { get; } = new string?[6];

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
