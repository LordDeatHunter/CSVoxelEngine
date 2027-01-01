using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.UI.Machines;

/// <summary>What a point on a machine's screen lands on.</summary>
public enum MachineHitKind : byte
{
    None,

    /// <summary>The panel, on nothing that acts.</summary>
    Panel,

    Close,

    /// <summary>A side, by its tile or by the chest or pipe drawn for it: picks it for the role buttons.</summary>
    Side,

    /// <summary>A role for the picked side.</summary>
    Role,

    /// <summary>CHANGE RECIPE, or BACK on the recipe grid.</summary>
    Recipes,

    /// <summary>A cell of the recipe grid.</summary>
    RecipeCell,
}

/// <summary>A <see cref="MachineHitKind"/> with the side, the role or the recipe (-1 auto) it names.</summary>
public readonly record struct MachineHit(MachineHitKind Kind, int Face = -1, SideRole Role = SideRole.Disabled, int Pick = -1);
