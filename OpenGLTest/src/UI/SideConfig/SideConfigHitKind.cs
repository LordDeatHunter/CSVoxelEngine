namespace VoxelEngine.UI.SideConfig;

/// <summary>What a point on the side configuration panel lands on (<see cref="SideConfigLayout.HitAt"/>).</summary>
public enum SideConfigHitKind : byte
{
    /// <summary>Outside the panel.</summary>
    None,

    /// <summary>The panel, on nothing that acts.</summary>
    Panel,

    /// <summary>The CLOSE button.</summary>
    Close,

    /// <summary>A side's connection toggle (a pipe's).</summary>
    Connection,

    /// <summary>One of a side's role buttons.</summary>
    Role,

    /// <summary>The name cell of a pipe side facing a station: cycles the port it works.</summary>
    Port,

    /// <summary>The RECIPE button, which switches between the side rows and the recipe grid (a machine's).</summary>
    Recipes,

    /// <summary>A cell of the recipe grid: auto or one recipe.</summary>
    RecipeCell,
}
