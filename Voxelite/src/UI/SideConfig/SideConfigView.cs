using System.Numerics;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Machines;

namespace VoxelEngine.UI.SideConfig;

/// <summary>
/// The side configuration (plans/TODO.md P-20), GL-free: whether it is up and the cell it was opened on; for a machine what its
/// own screen shows (<see cref="Machine"/>), for a pipe per side (<see cref="SideRoles.Faces"/> order) its role, whether it
/// connects and what stands against it, as the world last showed them, plus the pointer for the hover look. What a click does is <c>SideConfigInput</c>,
/// what is drawn <c>SideConfigRenderer</c>. Owned by <c>SideConfigInput</c>; main thread only.
/// </summary>
public sealed class SideConfigView
{
    public bool IsOpen { get; private set; }

    /// <summary>The configured cell.</summary>
    public (int X, int Y, int Z) Cell { get; private set; }

    /// <summary>The machine's screen, or null on a pipe, whose sides the rest describes.</summary>
    public MachineView? Machine { get; private set; }

    /// <summary>The pipe's name.</summary>
    public string Title { get; set; } = "";

    /// <summary>Each side's role.</summary>
    public SideRole[] Roles { get; } = new SideRole[6];

    /// <summary>Whether each side connects.</summary>
    public bool[] Connected { get; } = new bool[6];

    /// <summary>The name of what stands against each side, or null for nothing a pipe works with.</summary>
    public string?[] Neighbors { get; } = new string?[6];

    /// <summary>The names of the ports of the station against each side of a pipe, or null for no station there.</summary>
    public string[]?[] PortNames { get; } = new string[]?[6];

    /// <summary>The port each side works (an index into <see cref="PortNames"/>, -1 auto).</summary>
    public int[] Ports { get; } = new int[6];

    /// <summary>The pointer, canvas units, for the hover look.</summary>
    public Vector2? Hover { get; set; }

    public PanelTransition Transition { get; } = new();

    public void Open((int X, int Y, int Z) cell, MachineView? machine)
    {
        Cell = cell;
        Machine = machine;
        IsOpen = true;
    }

    public void Close() => IsOpen = false;
}
